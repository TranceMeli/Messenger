import type { AxiosAdapter, AxiosResponse, InternalAxiosRequestConfig } from 'axios'
import { AxiosError } from 'axios'
import { describe, expect, it, vi } from 'vitest'
import type { AuthResponse } from '@weeoo/models'
import { CSRF_HEADER, createApiClient, toApiProblem } from './client'

const auth = (token: string): AuthResponse => ({
  accessToken: token,
  expiresIn: 900,
  user: { id: 'u1', email: 'a@b.de', displayName: 'A' },
  deviceId: 'd1',
})

type Handler = (config: InternalAxiosRequestConfig) => { status: number; data?: unknown }

/** Baut einen Axios-Adapter, der Antworten aus einer Funktion erzeugt, ohne Netzwerk. */
function adapterFor(handler: Handler, calls: InternalAxiosRequestConfig[] = []): AxiosAdapter {
  return async (config) => {
    calls.push(config)
    const { status, data } = handler(config)
    const response = { status, data, statusText: '', headers: {}, config } as AxiosResponse
    if (status >= 400) {
      throw new AxiosError('fail', String(status), config, null, response)
    }
    return response
  }
}

describe('createApiClient', () => {
  it('sends the access token as bearer header', async () => {
    const calls: InternalAxiosRequestConfig[] = []
    const { http } = createApiClient({
      getAccessToken: () => 'tok',
      onSessionRefreshed: vi.fn(),
      onSessionExpired: vi.fn(),
      adapter: adapterFor(() => ({ status: 200, data: {} }), calls),
    })

    await http.get('/api/profile/me')

    expect(calls[0]?.headers.get('Authorization')).toBe('Bearer tok')
  })

  it('refreshes once on 401 and retries the original request', async () => {
    let token = 'old'
    const refreshed = vi.fn((a: AuthResponse) => (token = a.accessToken))
    const calls: InternalAxiosRequestConfig[] = []
    const { http } = createApiClient({
      getAccessToken: () => token,
      onSessionRefreshed: refreshed,
      onSessionExpired: vi.fn(),
      adapter: adapterFor((config) => {
        if (config.url === '/api/auth/refresh') return { status: 200, data: auth('new') }
        return config.headers.get('Authorization') === 'Bearer new'
          ? { status: 200, data: { ok: true } }
          : { status: 401 }
      }, calls),
    })

    const response = await http.get('/api/profile/me')

    expect(response.data).toEqual({ ok: true })
    expect(refreshed).toHaveBeenCalledTimes(1)
    const refreshCall = calls.find((c) => c.url === '/api/auth/refresh')
    expect(refreshCall?.headers.get(CSRF_HEADER)).toBe('1')
    expect(refreshCall?.withCredentials).toBe(true)
  })

  it('shares a single refresh between parallel requests', async () => {
    let token = 'old'
    const calls: InternalAxiosRequestConfig[] = []
    const { http } = createApiClient({
      getAccessToken: () => token,
      onSessionRefreshed: (a) => (token = a.accessToken),
      onSessionExpired: vi.fn(),
      adapter: adapterFor((config) => {
        if (config.url === '/api/auth/refresh') return { status: 200, data: auth('new') }
        return config.headers.get('Authorization') === 'Bearer new'
          ? { status: 200, data: {} }
          : { status: 401 }
      }, calls),
    })

    await Promise.all([http.get('/api/a'), http.get('/api/b'), http.get('/api/c')])

    expect(calls.filter((c) => c.url === '/api/auth/refresh')).toHaveLength(1)
  })

  it('ends the session when refresh fails', async () => {
    const expired = vi.fn()
    const { http } = createApiClient({
      getAccessToken: () => 'old',
      onSessionRefreshed: vi.fn(),
      onSessionExpired: expired,
      refreshRetryDelayMs: 0,
      adapter: adapterFor(() => ({ status: 401 })),
    })

    await expect(http.get('/api/profile/me')).rejects.toBeInstanceOf(AxiosError)
    expect(expired).toHaveBeenCalledTimes(1)
  })

  it('retries the refresh once when another tab rotated at the same time', async () => {
    let refreshCalls = 0
    let token = 'old'
    const { http } = createApiClient({
      getAccessToken: () => token,
      onSessionRefreshed: (a) => (token = a.accessToken),
      onSessionExpired: vi.fn(),
      refreshRetryDelayMs: 0,
      adapter: adapterFor((config) => {
        if (config.url === '/api/auth/refresh') {
          refreshCalls++
          return refreshCalls === 1 ? { status: 401 } : { status: 200, data: auth('new') }
        }
        return config.headers.get('Authorization') === 'Bearer new'
          ? { status: 200, data: {} }
          : { status: 401 }
      }),
    })

    const response = await http.get('/api/profile/me')

    expect(response.status).toBe(200)
    expect(refreshCalls).toBe(2)
  })

  it('does not try to refresh failed logins', async () => {
    const calls: InternalAxiosRequestConfig[] = []
    const expired = vi.fn()
    const { http } = createApiClient({
      getAccessToken: () => null,
      onSessionRefreshed: vi.fn(),
      onSessionExpired: expired,
      adapter: adapterFor(() => ({ status: 401 }), calls),
    })

    await expect(http.post('/api/auth/login', {})).rejects.toBeInstanceOf(AxiosError)

    expect(calls).toHaveLength(1)
    expect(expired).not.toHaveBeenCalled()
  })
})

describe('toApiProblem', () => {
  it('reads problem details from the response', async () => {
    const { http } = createApiClient({
      getAccessToken: () => null,
      onSessionRefreshed: vi.fn(),
      onSessionExpired: vi.fn(),
      adapter: adapterFor(() => ({ status: 409, data: { title: 'Doppelt', code: 'Conflict' } })),
    })

    const error = await http.post('/api/auth/register', {}).catch((e) => e)

    expect(toApiProblem(error)).toMatchObject({ title: 'Doppelt', code: 'Conflict', status: 409 })
  })

  it('reports a network problem when there is no response', () => {
    const error = new AxiosError('Network Error', 'ERR_NETWORK')

    expect(toApiProblem(error).title).toContain('Verbindung')
  })
})
