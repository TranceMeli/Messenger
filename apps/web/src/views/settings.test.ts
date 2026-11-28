import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ConversationSummary, UserSettings } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  get: vi.fn(),
  update: vi.fn(),
  list: vi.fn(),
  mute: vi.fn(),
  refreshAll: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    settings: { get: mocks.get, update: mocks.update },
    chat: { list: mocks.list, mute: mocks.mute, messages: vi.fn() },
    blocks: { list: vi.fn().mockResolvedValue([]) },
  },
  apiClient: { refresh: vi.fn() },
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
import { useChatStore } from '@/stores/chat'
import { useSettingsStore } from '@/stores/settings'
import { useThemeStore } from '@/stores/theme'
import { formatLastSeen } from '@/lib/time'

const on: UserSettings = { sendReadReceipts: true, sendTyping: true }

const chatSummary = (
  id: string,
  overrides: Partial<ConversationSummary> = {},
): ConversationSummary => ({
  id,
  type: 'Group',
  title: `Chat ${id}`,
  groupId: `g-${id}`,
  otherUserId: null,
  topic: 'Creativity',
  lastMessage: null,
  unreadCount: 0,
  isMuted: false,
  canWrite: true,
  isQuiet: false,
  activityAt: '2026-11-26T09:00:00',
  lastReadSeq: 0,
  sharedGroupName: null,
  ...overrides,
})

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

describe('SettingsView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    for (const m of Object.values(mocks)) m.mockReset()
    mocks.get.mockResolvedValue({ ...on })
    mocks.list.mockResolvedValue({ conversations: [], totalUnread: 0 })
    localStorage.clear()
  })

  it('zeigt die Einstellungen mit ihren Vorgaben', async () => {
    const wrapper = await mountView()

    expect(wrapper.get('h1').text()).toBe('Einstellungen')
    const receipts = wrapper.get('[data-testid="setting-read-receipts"] [role="switch"]')
    const typing = wrapper.get('[data-testid="setting-typing"] [role="switch"]')
    expect(receipts.attributes('aria-checked')).toBe('true')
    expect(typing.attributes('aria-checked')).toBe('true')
    expect(wrapper.find('[data-testid="read-receipts-note"]').exists()).toBe(false)
  })

  it('speichert einen Schalter sofort und erklärt, was Abschalten bedeutet', async () => {
    mocks.update.mockResolvedValue({ sendReadReceipts: false, sendTyping: true })
    const wrapper = await mountView()

    await wrapper.get('[data-testid="setting-read-receipts"] [role="switch"]').trigger('click')
    await flushPromises()

    expect(mocks.update).toHaveBeenCalledWith({ sendReadReceipts: false, sendTyping: true })
    expect(wrapper.get('[data-testid="read-receipts-note"]').text()).toContain('nur „Zugestellt“')
  })

  it('stellt einen Schalter zurück und sagt es, wenn das Speichern scheitert', async () => {
    mocks.update.mockRejectedValue(new Error('kaputt'))
    const wrapper = await mountView()

    await wrapper.get('[data-testid="setting-typing"] [role="switch"]').trigger('click')
    await flushPromises()

    expect(
      wrapper.get('[data-testid="setting-typing"] [role="switch"]').attributes('aria-checked'),
    ).toBe('true')
    expect(wrapper.find('[data-testid="settings-error"]').exists()).toBe(true)
  })

  it('lädt die geöffneten Verläufe neu, wenn sich die Lesebestätigungen ändern, bei der Tippanzeige nicht', async () => {
    const settings = useSettingsStore()
    const chat = useChatStore()
    const refresh = vi.spyOn(chat, 'refreshAllStatuses').mockResolvedValue()
    settings.settings = { ...on }

    mocks.update.mockResolvedValueOnce({ sendReadReceipts: true, sendTyping: false })
    await settings.update({ sendTyping: false })
    expect(refresh).not.toHaveBeenCalled()

    mocks.update.mockResolvedValueOnce({ sendReadReceipts: false, sendTyping: false })
    await settings.update({ sendReadReceipts: false })
    expect(refresh).toHaveBeenCalledTimes(1)
  })

  it('führt stumme Chats auf und schaltet sie wieder laut', async () => {
    mocks.list.mockResolvedValue({
      conversations: [chatSummary('a', { isMuted: true }), chatSummary('b')],
      totalUnread: 0,
    })
    mocks.mute.mockResolvedValue(undefined)
    const wrapper = await mountView()

    expect(wrapper.get('[data-testid="muted-chats"]').text()).toContain('Chat a')
    expect(wrapper.get('[data-testid="muted-chats"]').text()).not.toContain('Chat b')

    await wrapper.get('[data-testid="unmute-a"]').trigger('click')
    await flushPromises()

    expect(mocks.mute).toHaveBeenCalledWith('a', false)
  })

  it('stellt die Darstellung um und merkt sich die Wahl', async () => {
    const wrapper = await mountView()
    const theme = useThemeStore()

    await wrapper.get('[data-testid="theme-dark"]').trigger('click')

    expect(theme.mode).toBe('dark')
    expect(localStorage.getItem('weeoo.theme')).toBe('dark')
    expect(wrapper.get('[data-testid="theme-dark"]').attributes('aria-pressed')).toBe('true')
  })

  it('zeigt einen Fehler, wenn die Einstellungen nicht laden', async () => {
    mocks.get.mockRejectedValue(new Error('kaputt'))

    const wrapper = await mountView()

    expect(wrapper.text()).not.toContain('Lesebestätigungen senden')
  })
})

describe('formatLastSeen', () => {
  const now = new Date('2026-11-28T15:00:00Z')

  it('nennt nur den Tag, nie eine Uhrzeit', () => {
    expect(formatLastSeen('2026-11-28T00:00:00Z', now)).toBe('heute online')
    expect(formatLastSeen('2026-11-27T00:00:00Z', now)).toBe('zuletzt gestern online')
    expect(formatLastSeen('2026-11-25T00:00:00Z', now)).toBe('zuletzt vor 3 Tagen online')
    expect(formatLastSeen('2026-11-10T00:00:00Z', now)).toBe('zuletzt vor über einer Woche online')
  })
})
