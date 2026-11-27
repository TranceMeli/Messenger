import { AxiosError } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ChatMessageDto, ConversationSummary, ModerationReport } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  reportMessage: vi.fn(),
  groupReport: vi.fn(),
  messages: vi.fn(),
  reports: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    chat: { reportMessage: mocks.reportMessage, messages: mocks.messages, list: vi.fn() },
    groups: { report: mocks.groupReport },
    moderation: { reports: mocks.reports },
    blocks: { list: vi.fn() },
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

import GroupCard from '../GroupCard.vue'
import ReportDialog from '../ReportDialog.vue'
import ChatPane from './ChatPane.vue'
import MessageBubble from './MessageBubble.vue'
import MessageMenu from './MessageMenu.vue'
import GroupReportsView from '@/views/GroupReportsView.vue'
import { useChatStore } from '@/stores/chat'

const message = (overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: 'm1',
  conversationId: 'c1',
  seq: 1,
  senderId: 'u2',
  senderName: 'Ben',
  body: 'Das war nicht nett',
  createdAt: '2026-11-26T09:00:00',
  isMine: false,
  senderBlockedByMe: false,
  clientMessageId: null,
  status: null,
  readCount: null,
  recipientCount: null,
  ...overrides,
})

const summary = (overrides: Partial<ConversationSummary> = {}): ConversationSummary => ({
  id: 'c1',
  type: 'Group',
  title: 'Zeichnen & Musik',
  groupId: 'g1',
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

const problem = (status: number, title: string) =>
  new AxiosError('x', 'ERR_BAD_REQUEST', undefined, undefined, { status, data: { title } } as never)

describe('MessageMenu', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
  })

  const mountMenu = () =>
    mount(MessageMenu, { props: { text: 'Hallo', senderName: 'Ben' }, attachTo: document.body })

  it('is named after the sender and closed at first', () => {
    const wrapper = mountMenu()

    const button = wrapper.get('[data-testid="message-menu"]')
    expect(button.attributes('aria-label')).toBe('Menü für die Nachricht von Ben')
    expect(button.attributes('aria-expanded')).toBe('false')
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
  })

  it('opens a menu with copy and report and puts the focus on the first entry', async () => {
    const wrapper = mountMenu()

    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="message-menu"]').attributes('aria-expanded')).toBe('true')
    const items = wrapper.findAll('[role="menuitem"]')
    expect(items.map((i) => i.text())).toEqual(['Kopieren', 'Nachricht melden'])
    expect(document.activeElement).toBe(items[0]!.element)
  })

  it('closes on Escape and hands the focus back to the button', async () => {
    const wrapper = mountMenu()
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'Escape' })

    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
    expect(document.activeElement).toBe(wrapper.get('[data-testid="message-menu"]').element)
  })

  it('moves through the entries with the arrow keys and wraps around', async () => {
    const wrapper = mountMenu()
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()
    const items = wrapper.findAll('[role="menuitem"]')

    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[1]!.element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[0]!.element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'ArrowUp' })
    expect(document.activeElement).toBe(items[1]!.element)
  })

  it('closes when the user clicks elsewhere', async () => {
    const wrapper = mountMenu()
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }))
    await flushPromises()

    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
  })

  it('copies the text to the clipboard and announces it', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined)
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
    const wrapper = mountMenu()
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    await wrapper.get('[data-testid="menu-copy"]').trigger('click')
    await flushPromises()

    expect(writeText).toHaveBeenCalledWith('Hallo')
    expect(wrapper.get('[role="status"]').text()).toBe('Kopiert')
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
  })

  it('does not fail when the clipboard is not available', async () => {
    Object.defineProperty(navigator, 'clipboard', {
      value: { writeText: vi.fn().mockRejectedValue(new Error('x')) },
      configurable: true,
    })
    const wrapper = mountMenu()
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    await wrapper.get('[data-testid="menu-copy"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[role="status"]').exists()).toBe(false)
  })

  it('asks to report and closes', async () => {
    const wrapper = mountMenu()
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    await wrapper.get('[data-testid="menu-report"]').trigger('click')

    expect(wrapper.emitted('report')).toHaveLength(1)
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
  })
})

describe('MessageBubble menu', () => {
  const props = { showName: true, showAvatar: true, group: true }

  it('offers the menu on other peoples messages with their seq', async () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ seq: 7 }) },
      attachTo: document.body,
    })

    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="menu-report"]').trigger('click')

    expect(wrapper.emitted('report')).toEqual([[7]])
  })

  it('does not offer to report own messages', async () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ isMine: true, status: 'Sent' }) },
      attachTo: document.body,
    })

    // Eigene Nachrichten haben ein Menü (Bearbeiten, Löschen), aber ohne „Nachricht melden“.
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    expect(wrapper.find('[data-testid="menu-report"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('does not offer the menu while a blocked message is collapsed', () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ senderBlockedByMe: true }) },
    })

    expect(wrapper.find('[data-testid="message-menu"]').exists()).toBe(false)
  })
})

describe('ReportDialog for a message', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
  })

  const mountDialog = (privateVia: string | null = null) =>
    mount(ReportDialog, {
      props: {
        open: true,
        name: 'Ben',
        message: { conversationId: 'c1', seq: 4, text: 'Das war nicht nett', privateVia },
      },
      attachTo: document.body,
    })

  const pick = (reason: string) => {
    const radio = document.body.querySelector<HTMLInputElement>(`input[value="${reason}"]`)!
    radio.checked = true
    radio.dispatchEvent(new Event('change'))
  }

  it('quotes the message and explains who sees the report', () => {
    const wrapper = mountDialog()

    expect(document.body.querySelector('[data-testid="report-quote"]')?.textContent).toContain(
      'Das war nicht nett',
    )
    expect(document.body.textContent).toContain('Nachricht von Ben melden')
    expect(document.body.textContent).toContain('nur die Moderatoren dieser Gruppe')
    wrapper.unmount()
  })

  it('names the responsible group and says that only this message is shared for private messages', () => {
    const wrapper = mountDialog('Zeichnen & Musik')

    const note =
      document.body.querySelector('[data-testid="report-private-note"]')?.textContent ?? ''
    expect(note).toContain('private Nachricht')
    expect(note).toContain('„Zeichnen & Musik“')
    expect(note).toContain('nicht euren ganzen Chat')
    wrapper.unmount()
  })

  it('sends the report for the message with the chosen reason and text', async () => {
    mocks.reportMessage.mockResolvedValue(undefined)
    const wrapper = mountDialog()
    pick('Harassment')
    const textarea = document.body.querySelector('textarea')!
    textarea.value = '  Bitte prüfen  '
    textarea.dispatchEvent(new Event('input'))

    ;(document.body.querySelector('[data-testid="report-send"]') as HTMLElement).click()
    await flushPromises()

    expect(mocks.reportMessage).toHaveBeenCalledWith('c1', 4, 'Harassment', 'Bitte prüfen')
    expect(mocks.groupReport).not.toHaveBeenCalled()
    expect(wrapper.emitted('reported')).toHaveLength(1)
    wrapper.unmount()
  })

  it('requires a reason', async () => {
    const wrapper = mountDialog()

    ;(document.body.querySelector('[data-testid="report-send"]') as HTMLElement).click()
    await flushPromises()

    expect(mocks.reportMessage).not.toHaveBeenCalled()
    expect(document.body.textContent).toContain('Bitte wähle einen Grund aus.')
    wrapper.unmount()
  })

  it('removes the reason hint as soon as a reason is chosen', async () => {
    const wrapper = mountDialog()
    ;(document.body.querySelector('[data-testid="report-send"]') as HTMLElement).click()
    await flushPromises()
    expect(document.body.textContent).toContain('Bitte wähle einen Grund aus.')

    pick('Spam')
    await flushPromises()

    expect(document.body.textContent).not.toContain('Bitte wähle einen Grund aus.')
    wrapper.unmount()
  })

  it('shows the server answer, for example when no moderation is responsible', async () => {
    mocks.reportMessage.mockRejectedValue(
      problem(409, 'Für diese Nachricht ist keine Moderation zuständig.'),
    )
    const wrapper = mountDialog()
    pick('Spam')

    ;(document.body.querySelector('[data-testid="report-send"]') as HTMLElement).click()
    await flushPromises()

    expect(document.body.textContent).toContain('keine Moderation zuständig')
    expect(wrapper.emitted('reported')).toBeUndefined()
    wrapper.unmount()
  })
})

describe('reporting from the chat', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
  })

  async function mountPane(conversation: ConversationSummary, messages: ChatMessageDto[]) {
    const pinia = createPinia()
    setActivePinia(pinia)
    mocks.messages.mockResolvedValue({ messages, hasMore: false, lastSeq: messages.length })
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
    })
    await router.push('/chat/c1')
    await router.isReady()
    const chat = useChatStore()
    chat.conversations = [conversation]
    chat.listLoaded = true
    const wrapper = mount(ChatPane, {
      props: { conversationId: 'c1' },
      global: { plugins: [pinia, router] },
      attachTo: document.body,
    })
    await flushPromises()
    return wrapper
  }

  it('opens the dialog with the text of the chosen message and thanks the reporter afterwards', async () => {
    mocks.reportMessage.mockResolvedValue(undefined)
    const wrapper = await mountPane(summary(), [
      message({ seq: 1, body: 'Erste' }),
      message({ seq: 2, body: 'Zweite, gemeldet' }),
    ])

    await wrapper.get('[data-testid="message-2"] [data-testid="message-menu"]').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="message-2"] [data-testid="menu-report"]').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="report-quote"]')?.textContent).toContain(
      'Zweite, gemeldet',
    )
    const radio = document.body.querySelector<HTMLInputElement>('input[value="Spam"]')!
    radio.checked = true
    radio.dispatchEvent(new Event('change'))
    ;(document.body.querySelector('[data-testid="report-send"]') as HTMLElement).click()
    await flushPromises()

    expect(mocks.reportMessage).toHaveBeenCalledWith('c1', 2, 'Spam', null)
    expect(wrapper.get('[data-testid="report-notice"]').text()).toContain(
      'bei den Moderatoren angekommen',
    )
    expect(document.body.querySelector('[role="dialog"]')).toBeNull()
    wrapper.unmount()
  })

  it('tells the reporter of a private message which group moderates it', async () => {
    const wrapper = await mountPane(
      summary({ type: 'Direct', groupId: null, title: 'Ben', sharedGroupName: 'Gaming' }),
      [message({ seq: 1 })],
    )

    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="menu-report"]').trigger('click')
    await flushPromises()

    expect(
      document.body.querySelector('[data-testid="report-private-note"]')?.textContent,
    ).toContain('„Gaming“')
    wrapper.unmount()
  })
})

describe('moderation view with a reported message', () => {
  const report = (overrides: Partial<ModerationReport> = {}): ModerationReport => ({
    id: 'r1',
    reportedUserId: 'p',
    reportedName: 'Pia',
    reportedRole: 'Member',
    reporterName: 'Rita',
    reason: 'Harassment',
    details: null,
    status: 'Open',
    createdAt: '2026-11-26T10:00:00',
    canAct: true,
    messageText: 'Das war nicht nett',
    messageSentAt: '2026-11-26T09:55:00',
    messageSource: 'Group',
    ...overrides,
  })

  async function mountReports(reports: ModerationReport[]) {
    mocks.reports.mockResolvedValue(reports)
    const pinia = createPinia()
    setActivePinia(pinia)
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        { path: '/groups/:id', component: { template: '<p />' } },
        { path: '/groups/:id/reports', component: GroupReportsView },
      ],
    })
    await router.push('/groups/g1/reports')
    await router.isReady()
    const wrapper = mount(GroupReportsView, { global: { plugins: [pinia, router] } })
    await flushPromises()
    return wrapper
  }

  it('shows the copied message with its time and source', async () => {
    const wrapper = await mountReports([report()])

    const quote = wrapper.get('[data-testid="reported-message"]')
    expect(quote.text()).toContain('Gemeldete Nachricht von Pia')
    expect(quote.text()).toContain('Das war nicht nett')
    expect(wrapper.get('[data-testid="message-source"]').text()).toContain('Aus dem Gruppenchat')
  })

  it('marks private messages as shared on purpose', async () => {
    const wrapper = await mountReports([report({ messageSource: 'Direct' })])

    expect(wrapper.get('[data-testid="message-source"]').text()).toContain('private')
    expect(wrapper.get('[data-testid="message-source"]').text()).toContain(
      'nur diese Nachricht geteilt',
    )
  })

  it('shows no message block for reports about a person', async () => {
    const wrapper = await mountReports([
      report({ messageText: null, messageSentAt: null, messageSource: null }),
    ])

    expect(wrapper.find('[data-testid="reported-message"]').exists()).toBe(false)
  })

  it('shows the text as plain text', async () => {
    const wrapper = await mountReports([report({ messageText: '<b>fett</b>' })])

    expect(wrapper.get('[data-testid="reported-message"]').text()).toContain('<b>fett</b>')
    expect(wrapper.find('[data-testid="reported-message"] b').exists()).toBe(false)
  })
})

describe('GroupCard quiet badge', () => {
  const group = {
    id: 'g1',
    name: 'Zeichnen',
    topic: 'Creativity',
    status: 'Active',
    memberCount: 4,
    role: 'Member',
    isMuted: false,
    seeksMembers: false,
    joinedAt: '2026-11-25T10:00:00',
    interests: [],
    reasons: [],
  } as never

  async function mountCard(status: string) {
    const pinia = createPinia()
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
    })
    await router.push('/')
    return mount(GroupCard, {
      props: { group: { ...(group as object), status } as never },
      global: { plugins: [pinia, router] },
    })
  }

  it('says “Ruhig” for quiet groups and nothing for active ones', async () => {
    expect((await mountCard('Inactive')).get('[data-testid="quiet-badge"]').text()).toBe('Ruhig')
    expect((await mountCard('Active')).find('[data-testid="quiet-badge"]').exists()).toBe(false)
  })
})
