import type { AxiosAdapter, AxiosResponse, InternalAxiosRequestConfig } from 'axios'
import { AxiosError } from 'axios'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { setLocale } from '@weeoo/i18n'
import { createApiClient, toApiProblem } from './client'

afterEach(() => setLocale('de', { persist: false }))

function clientWith(calls: InternalAxiosRequestConfig[]) {
  const adapter: AxiosAdapter = async (config) => {
    calls.push(config)
    return { status: 200, data: {}, statusText: '', headers: {}, config } as AxiosResponse
  }
  return createApiClient({
    getAccessToken: () => null,
    onSessionRefreshed: vi.fn(),
    onSessionExpired: vi.fn(),
    adapter,
  })
}

describe('Sprache der Anfragen', () => {
  it('sendet die gewählte Sprache als Accept-Language, damit der Server passend antwortet', async () => {
    const calls: InternalAxiosRequestConfig[] = []
    const { http } = clientWith(calls)

    await http.get('/api/profile/me')
    setLocale('en', { persist: false })
    await http.get('/api/profile/me')

    expect(calls[0]?.headers.get('Accept-Language')).toBe('de')
    expect(calls[1]?.headers.get('Accept-Language')).toBe('en')
  })
})

describe('Fehlermeldungen des Clients', () => {
  const offline = new AxiosError('Network Error', 'ERR_NETWORK')

  it('sind auf Deutsch, solange Deutsch gewählt ist', () => {
    expect(toApiProblem(offline).title).toBe(
      'Keine Verbindung zum Server. Bitte prüfe deine Internetverbindung.',
    )
    expect(toApiProblem(new Error('x')).title).toBe('Es ist ein unerwarteter Fehler aufgetreten.')
  })

  it('folgen der gewählten Sprache', () => {
    setLocale('en', { persist: false })
    expect(toApiProblem(offline).title).toBe(
      'No connection to the server. Please check your internet connection.',
    )
    expect(toApiProblem(new Error('x')).title).toBe('An unexpected error occurred.')
    const failed = new AxiosError('x', '500', undefined, null, {
      status: 500,
      data: null,
      statusText: '',
      headers: {},
      config: {} as never,
    })
    expect(toApiProblem(failed).title).toBe('The request failed.')
  })
})
