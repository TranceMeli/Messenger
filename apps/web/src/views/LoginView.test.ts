import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { AxiosError } from 'axios'

const mocks = vi.hoisted(() => ({ login: vi.fn(), refresh: vi.fn() }))

vi.mock('@/services/api', () => ({
  api: { auth: { login: mocks.login, register: vi.fn(), logout: vi.fn() } },
  apiClient: { refresh: mocks.refresh },
}))

import LoginView from './LoginView.vue'
import { useAuthStore } from '@/stores/auth'

function setup(path = '/login') {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<p>Start</p>' } },
      { path: '/login', component: LoginView },
      { path: '/register', component: { template: '<p>Reg</p>' } },
    ],
  })
  void router.push(path)
  return { pinia, router }
}

async function mountLogin(path?: string) {
  const { pinia, router } = setup(path)
  await router.isReady()
  const wrapper = mount(LoginView, { global: { plugins: [pinia, router] } })
  return { wrapper, router }
}

const problem = (status: number, title: string) =>
  new AxiosError('x', String(status), undefined, undefined, {
    status,
    data: { title },
    statusText: '',
    headers: {},
    config: {} as never,
  })

describe('LoginView', () => {
  beforeEach(() => vi.clearAllMocks())

  it('shows validation errors and does not call the API for empty input', async () => {
    const { wrapper } = await mountLogin()

    await wrapper.get('form').trigger('submit')

    expect(wrapper.text()).toContain('Bitte gib deine E-Mail-Adresse ein.')
    expect(wrapper.text()).toContain('Bitte gib dein Passwort ein.')
    expect(mocks.login).not.toHaveBeenCalled()
  })

  it('logs in and navigates to the start page', async () => {
    mocks.login.mockResolvedValue({
      accessToken: 't',
      expiresIn: 900,
      user: { id: '1', email: 'a@b.de', displayName: 'Mel' },
      deviceId: 'd',
    })
    const { wrapper, router } = await mountLogin()

    await wrapper.get('input[type="email"]').setValue('a@b.de')
    await wrapper.get('input[type="password"]').setValue('Passwort1234')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.login).toHaveBeenCalledOnce()
    expect(useAuthStore().isAuthenticated).toBe(true)
    expect(router.currentRoute.value.path).toBe('/')
  })

  it('shows the server message when credentials are wrong', async () => {
    mocks.login.mockRejectedValue(problem(401, 'E-Mail oder Passwort ist falsch.'))
    const { wrapper } = await mountLogin()

    await wrapper.get('input[type="email"]').setValue('a@b.de')
    await wrapper.get('input[type="password"]').setValue('falsch')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(wrapper.get('[role="alert"]').text()).toContain('E-Mail oder Passwort ist falsch.')
    expect(useAuthStore().isAuthenticated).toBe(false)
  })

  it('ignores external redirect targets after login', async () => {
    mocks.login.mockResolvedValue({
      accessToken: 't',
      expiresIn: 900,
      user: { id: '1', email: 'a@b.de', displayName: 'Mel' },
      deviceId: 'd',
    })
    const { wrapper, router } = await mountLogin('/login?redirect=//evil.example')

    await wrapper.get('input[type="email"]').setValue('a@b.de')
    await wrapper.get('input[type="password"]').setValue('Passwort1234')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(router.currentRoute.value.path).toBe('/')
  })

  it('tells the user when the session expired', async () => {
    const { wrapper } = await mountLogin('/login?expired=1')

    expect(wrapper.text()).toContain('Deine Sitzung ist abgelaufen')
  })
})
