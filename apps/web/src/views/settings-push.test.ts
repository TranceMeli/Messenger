import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'

const mocks = vi.hoisted(() => ({
  get: vi.fn(),
  list: vi.fn(),
  test: vi.fn(),
  status: vi.fn(),
  enable: vi.fn(),
  disable: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    settings: { get: mocks.get, update: vi.fn() },
    chat: { list: mocks.list, mute: vi.fn(), messages: vi.fn() },
    push: { test: mocks.test },
    blocks: { list: vi.fn().mockResolvedValue([]) },
  },
  apiClient: { refresh: vi.fn() },
}))
vi.mock('@/lib/push', () => ({
  pushStatus: mocks.status,
  enablePush: mocks.enable,
  disablePush: mocks.disable,
  syncPushSubscription: vi.fn(),
}))
vi.mock('@weeoo/signalr-client', () => ({
  createChatConnection: () => ({
    start: vi.fn(),
    stop: vi.fn(),
    typing: vi.fn(),
    delivered: vi.fn(),
  }),
}))

import SettingsView from './SettingsView.vue'

async function mountView() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/profile', component: { template: '<div />' } },
      { path: '/devices', component: { template: '<div />' } },
      { path: '/matching', component: { template: '<div />' } },
    ],
  })
  await router.push('/')
  await router.isReady()
  const wrapper = mount(SettingsView, { global: { plugins: [router] } })
  await flushPromises()
  return wrapper
}

const toggle = (w: Awaited<ReturnType<typeof mountView>>) =>
  w.get('[data-testid="push-row"] [role="switch"]')

describe('SettingsView: Mitteilungen auf diesem Gerät', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    for (const m of Object.values(mocks)) m.mockReset()
    mocks.get.mockResolvedValue({ sendReadReceipts: true, sendTyping: true })
    mocks.list.mockResolvedValue({ conversations: [], totalUnread: 0 })
    mocks.status.mockResolvedValue({ state: 'off' })
  })

  it('zeigt „ausgeschaltet“ mit dem Schalter', async () => {
    const wrapper = await mountView()

    expect(toggle(wrapper).attributes('aria-checked')).toBe('false')
    expect(wrapper.get('[data-testid="push-row"]').text()).toContain(
      'Du bekommst keine Mitteilungen auf diesem Gerät',
    )
    expect(wrapper.find('[data-testid="push-test"]').exists()).toBe(false)
  })

  it('schaltet ein, zeigt „eingeschaltet“ und bietet die Testmitteilung an', async () => {
    mocks.enable.mockResolvedValue('on')
    const wrapper = await mountView()

    await toggle(wrapper).trigger('click')
    await flushPromises()

    expect(mocks.enable).toHaveBeenCalled()
    expect(toggle(wrapper).attributes('aria-checked')).toBe('true')
    expect(wrapper.get('[data-testid="push-row"]').text()).toContain('nie den Text')
    expect(wrapper.find('[data-testid="push-test"]').exists()).toBe(true)
  })

  it('zeigt „im Browser blockiert“, wenn der Nutzer ablehnt', async () => {
    mocks.enable.mockResolvedValue('blocked')
    const wrapper = await mountView()

    await toggle(wrapper).trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="push-blocked"]').text()).toContain('Im Browser blockiert')
    expect(wrapper.find('[data-testid="push-row"] [role="switch"]').exists()).toBe(false)
  })

  it('zeigt „hier nicht verfügbar“ mit dem Grund', async () => {
    mocks.status.mockResolvedValue({ state: 'unavailable', reason: 'browser' })
    let wrapper = await mountView()
    expect(wrapper.get('[data-testid="push-unavailable"]').text()).toContain(
      'Browser unterstützt keine',
    )

    mocks.status.mockResolvedValue({ state: 'unavailable', reason: 'server' })
    wrapper = await mountView()
    expect(wrapper.get('[data-testid="push-unavailable"]').text()).toContain(
      'Server ist für Mitteilungen nicht eingerichtet',
    )
  })

  it('schaltet aus', async () => {
    mocks.status.mockResolvedValue({ state: 'on' })
    mocks.disable.mockResolvedValue(undefined)
    const wrapper = await mountView()
    expect(toggle(wrapper).attributes('aria-checked')).toBe('true')

    await toggle(wrapper).trigger('click')
    await flushPromises()

    expect(mocks.disable).toHaveBeenCalled()
    expect(toggle(wrapper).attributes('aria-checked')).toBe('false')
  })

  it('sagt es, wenn das Einschalten scheitert, und lädt den Zustand neu', async () => {
    mocks.enable.mockRejectedValue(new Error('kaputt'))
    const wrapper = await mountView()

    await toggle(wrapper).trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="push-error"]').exists()).toBe(true)
    expect(mocks.status).toHaveBeenCalledTimes(2)
  })

  it('schickt die Testmitteilung', async () => {
    mocks.status.mockResolvedValue({ state: 'on' })
    mocks.test.mockResolvedValue(undefined)
    const wrapper = await mountView()

    await wrapper.get('[data-testid="push-test"]').trigger('click')
    await flushPromises()

    expect(mocks.test).toHaveBeenCalled()
    expect(wrapper.get('[data-testid="push-notice"]').text()).toContain('unterwegs')
  })
})
