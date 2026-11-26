import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { AuthResponse } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  login: vi.fn(),
  register: vi.fn(),
  logout: vi.fn(),
  refresh: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: { auth: { login: mocks.login, register: mocks.register, logout: mocks.logout } },
  apiClient: { refresh: mocks.refresh },
}))

import { useAuthStore } from './auth'

const auth = (token = 'tok'): AuthResponse => ({
  accessToken: token,
  expiresIn: 900,
  user: { id: 'u1', email: 'a@b.de', displayName: 'Mel' },
  deviceId: 'd1',
})

describe('auth store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    localStorage.clear()
  })

  it('starts unknown and restores the session via refresh cookie', async () => {
    mocks.refresh.mockResolvedValue(auth('restored'))
    const store = useAuthStore()
    expect(store.status).toBe('unknown')

    await store.initialize()

    expect(store.status).toBe('authenticated')
    expect(store.accessToken).toBe('restored')
    expect(store.user?.displayName).toBe('Mel')
  })

  it('becomes anonymous when refresh fails', async () => {
    mocks.refresh.mockResolvedValue(null)
    const store = useAuthStore()

    await store.initialize()

    expect(store.status).toBe('anonymous')
    expect(store.accessToken).toBeNull()
  })

  it('initializes only once', async () => {
    mocks.refresh.mockResolvedValue(null)
    const store = useAuthStore()

    await Promise.all([store.initialize(), store.initialize()])

    expect(mocks.refresh).toHaveBeenCalledTimes(1)
  })

  it('logs in as a web device with a stable device identifier', async () => {
    mocks.login.mockResolvedValue(auth())
    const store = useAuthStore()

    await store.login(' a@b.de ', 'Passwort1234')
    await store.login('a@b.de', 'Passwort1234')

    const first = mocks.login.mock.calls[0]![0]
    const second = mocks.login.mock.calls[1]![0]
    expect(first).toMatchObject({ email: 'a@b.de', platform: 'Web' })
    expect(first.deviceIdentifier).toBeTruthy()
    expect(second.deviceIdentifier).toBe(first.deviceIdentifier)
    expect(store.isAuthenticated).toBe(true)
  })

  it('keeps the access token out of web storage', async () => {
    mocks.login.mockResolvedValue(auth('geheim-token'))
    const store = useAuthStore()

    await store.login('a@b.de', 'Passwort1234')

    const stored = JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage })
    expect(stored).not.toContain('geheim-token')
  })

  it('does not become authenticated when login fails', async () => {
    mocks.login.mockRejectedValue(new Error('401'))
    const store = useAuthStore()

    await expect(store.login('a@b.de', 'falsch')).rejects.toThrow()

    expect(store.isAuthenticated).toBe(false)
  })

  it('registers and signs in', async () => {
    mocks.register.mockResolvedValue(auth())
    const store = useAuthStore()

    await store.register(' Mel ', 'a@b.de', 'Passwort1234')

    expect(mocks.register.mock.calls[0]![0]).toMatchObject({ displayName: 'Mel', platform: 'Web' })
    expect(store.user?.id).toBe('u1')
  })

  it('clears the local session on logout even if the server is unreachable', async () => {
    mocks.login.mockResolvedValue(auth())
    mocks.logout.mockRejectedValue(new Error('offline'))
    const store = useAuthStore()
    await store.login('a@b.de', 'Passwort1234')

    await store.logout()

    expect(store.status).toBe('anonymous')
    expect(store.accessToken).toBeNull()
    expect(store.user).toBeNull()
  })
})
