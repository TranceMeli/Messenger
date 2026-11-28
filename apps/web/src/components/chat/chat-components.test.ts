import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { Component } from 'vue'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ChatMessageDto, ConversationSummary } from '@weeoo/models'
import { clearDrafts, drafts, setDraft } from '@/lib/drafts'

const mocks = vi.hoisted(() => ({ receipts: vi.fn() }))

vi.mock('@/services/api', () => ({
  api: {
    chat: { receipts: mocks.receipts, list: vi.fn(), messages: vi.fn() },
    groups: { detail: vi.fn() },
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

import Composer from './Composer.vue'
import ConversationRow from './ConversationRow.vue'
import LocalBubble from './LocalBubble.vue'
import MessageBubble from './MessageBubble.vue'
import MessageList from './MessageList.vue'
import MessageStatus from './MessageStatus.vue'
import ReceiptsDialog from './ReceiptsDialog.vue'
import TypingIndicator from './TypingIndicator.vue'
import ChatList from './ChatList.vue'
import { useChatStore } from '@/stores/chat'

const message = (overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: 'm1',
  conversationId: 'c1',
  seq: 1,
  senderId: 'u2',
  senderName: 'Ben',
  body: 'Hallo <b>Welt</b>',
  createdAt: '2026-11-26T09:00:00',
  isMine: false,
  senderBlockedByMe: false,
  clientMessageId: null,
  status: null,
  readCount: null,
  recipientCount: null,
  ...overrides,
})

const conversation = (overrides: Partial<ConversationSummary> = {}): ConversationSummary => ({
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

async function withRouter(component: Component, props: Record<string, unknown> = {}) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
  })
  await router.push('/chats')
  await router.isReady()
  return mount(component as never, { props: props as never, global: { plugins: [pinia, router] } })
}

describe('MessageStatus', () => {
  it.each([
    ['Pending', 'Wird gesendet'],
    ['Sent', 'Gesendet'],
    ['Delivered', 'Zugestellt'],
    ['Read', 'Gelesen'],
  ] as const)('names %s in words, not only with a symbol or colour', (status, text) => {
    const wrapper = mount(MessageStatus, { props: { status } })

    expect(wrapper.text()).toContain(text)
  })

  it('shows the pending wording visibly and hides the others from the eye but not from screen readers', () => {
    expect(
      mount(MessageStatus, { props: { status: 'Pending' } })
        .find('.sr-only')
        .exists(),
    ).toBe(false)
    expect(
      mount(MessageStatus, { props: { status: 'Read' } })
        .find('.sr-only')
        .exists(),
    ).toBe(true)
  })
})

describe('MessageBubble', () => {
  const props = { showName: true, showAvatar: true, group: true }

  it('shows text as plain text, never as HTML', () => {
    const wrapper = mount(MessageBubble, { props: { ...props, message: message() } })

    expect(wrapper.text()).toContain('Hallo <b>Welt</b>')
    expect(wrapper.find('b').exists()).toBe(false)
  })

  it('shows the sender name only when asked to', () => {
    expect(mount(MessageBubble, { props: { ...props, message: message() } }).text()).toContain(
      'Ben',
    )
    expect(
      mount(MessageBubble, { props: { ...props, showName: false, message: message() } }).text(),
    ).not.toContain('Ben')
  })

  it('shows the status of own messages and “Gelesen von n” in groups, which opens the receipts', async () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...props,
        message: message({ isMine: true, status: 'Delivered', readCount: 2, recipientCount: 3 }),
      },
    })

    expect(wrapper.get('[data-testid="message-status"]').attributes('data-status')).toBe(
      'Delivered',
    )
    await wrapper.get('[data-testid="read-by"]').trigger('click')

    expect(wrapper.get('[data-testid="read-by"]').text()).toBe('Gelesen von 2')
    expect(wrapper.emitted('receipts')).toEqual([[1]])
  })

  it('does not offer “Gelesen von” in private chats or while nobody has read it', () => {
    const own = message({ isMine: true, status: 'Read', readCount: 1, recipientCount: 1 })

    expect(
      mount(MessageBubble, { props: { ...props, group: false, message: own } })
        .find('[data-testid="read-by"]')
        .exists(),
    ).toBe(false)
    expect(
      mount(MessageBubble, {
        props: {
          ...props,
          message: message({ isMine: true, status: 'Sent', readCount: 0, recipientCount: 3 }),
        },
      })
        .find('[data-testid="read-by"]')
        .exists(),
    ).toBe(false)
  })

  it('collapses messages of blocked people and reveals them on request', async () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ senderBlockedByMe: true }) },
    })

    expect(wrapper.get('[data-testid="blocked-message"]').text()).toContain(
      'Nachricht einer blockierten Person',
    )
    expect(wrapper.text()).not.toContain('Hallo')

    await wrapper.get('button').trigger('click')

    expect(wrapper.text()).toContain('Hallo')
    expect(wrapper.find('[data-testid="blocked-message"]').exists()).toBe(false)
  })
})

describe('LocalBubble', () => {
  it('shows a pending message with the pending status and no actions', () => {
    const wrapper = mount(LocalBubble, {
      props: {
        message: { id: 'l', body: 'Hi', createdAt: '2026-11-26T09:00:00', state: 'pending' },
      },
    })

    expect(wrapper.text()).toContain('Wird gesendet')
    expect(wrapper.find('[data-testid="retry"]').exists()).toBe(false)
  })

  it('explains a failed message and offers to retry or discard it', async () => {
    const wrapper = mount(LocalBubble, {
      props: {
        message: {
          id: 'l',
          body: 'Hi',
          createdAt: '2026-11-26T09:00:00',
          state: 'failed',
          error: 'Keine Verbindung.',
        },
      },
    })

    expect(wrapper.text()).toContain('Nicht gesendet')
    expect(wrapper.text()).toContain('Keine Verbindung.')
    await wrapper.get('[data-testid="retry"]').trigger('click')
    await wrapper.get('[data-testid="discard"]').trigger('click')
    expect(wrapper.emitted('retry')).toHaveLength(1)
    expect(wrapper.emitted('discard')).toHaveLength(1)
  })
})

describe('Composer', () => {
  beforeEach(() => clearDrafts())

  const mountComposer = () =>
    mount(Composer, { props: { conversationId: 'c1' }, attachTo: document.body })

  it('sends on Enter and clears the field', async () => {
    const wrapper = mountComposer()
    const field = wrapper.get('textarea')
    await field.setValue('  Hallo  ')

    await field.trigger('keydown', { key: 'Enter' })

    expect(wrapper.emitted('send')).toEqual([['Hallo']])
    expect((field.element as HTMLTextAreaElement).value).toBe('')
  })

  it('keeps Umschalt+Enter for a new line', async () => {
    const wrapper = mountComposer()
    const field = wrapper.get('textarea')
    await field.setValue('Zeile')

    await field.trigger('keydown', { key: 'Enter', shiftKey: true })

    expect(wrapper.emitted('send')).toBeUndefined()
  })

  it('does not send while an input method is composing', async () => {
    const wrapper = mountComposer()
    const field = wrapper.get('textarea')
    await field.setValue('にほん')

    await field.trigger('keydown', { key: 'Enter', isComposing: true })

    expect(wrapper.emitted('send')).toBeUndefined()
  })

  it('disables sending for blank text and too long text', async () => {
    const wrapper = mountComposer()
    const send = wrapper.get('[data-testid="send"]')
    expect(send.attributes('disabled')).toBeDefined()

    await wrapper.get('textarea').setValue('   ')
    expect(send.attributes('disabled')).toBeDefined()

    await wrapper.get('textarea').setValue('x'.repeat(4001))
    expect(send.attributes('disabled')).toBeDefined()
    expect(wrapper.get('[data-testid="counter"]').text()).toBe('4001 / 4000')

    await wrapper.get('textarea').setValue('Hallo')
    expect(send.attributes('disabled')).toBeUndefined()
  })

  it('shows the counter only when the limit is near', async () => {
    const wrapper = mountComposer()

    await wrapper.get('textarea').setValue('kurz')
    expect(wrapper.find('[data-testid="counter"]').exists()).toBe(false)

    await wrapper.get('textarea').setValue('x'.repeat(3600))
    expect(wrapper.find('[data-testid="counter"]').exists()).toBe(true)
  })

  it('reports typing only for real text', async () => {
    const wrapper = mountComposer()

    // setValue löst selbst das input-Ereignis aus.
    await wrapper.get('textarea').setValue('   ')
    expect(wrapper.emitted('typing')).toBeUndefined()

    await wrapper.get('textarea').setValue('Hi')
    expect(wrapper.emitted('typing')).toHaveLength(1)
  })

  it('keeps a draft per conversation and restores it', async () => {
    const wrapper = mountComposer()
    await wrapper.get('textarea').setValue('Halbfertig')
    await wrapper.get('textarea').trigger('input')

    expect(drafts['c1']).toBe('Halbfertig')

    const again = mountComposer()
    expect((again.get('textarea').element as HTMLTextAreaElement).value).toBe('Halbfertig')

    await wrapper.setProps({ conversationId: 'c2' })
    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe('')
  })

  it('drops the draft after sending', async () => {
    const wrapper = mountComposer()
    await wrapper.get('textarea').setValue('Hallo')
    await wrapper.get('textarea').trigger('input')

    await wrapper.get('textarea').trigger('keydown', { key: 'Enter' })

    expect(drafts['c1']).toBeUndefined()
  })
})

describe('drafts', () => {
  it('forgets empty drafts and clears everything on request', () => {
    setDraft('a', 'Text')
    setDraft('b', '   ')
    expect(drafts).toEqual({ a: 'Text' })

    clearDrafts()

    expect(drafts).toEqual({})
  })
})

describe('TypingIndicator', () => {
  it.each([
    [['Ben'], 'Ben schreibt …'],
    [['Ben', 'Mia'], 'Ben und Mia schreiben …'],
    [['Ben', 'Mia', 'Tim'], 'Mehrere schreiben …'],
  ])('words %j as “%s”', (names, text) => {
    expect(mount(TypingIndicator, { props: { names } }).text()).toContain(text)
  })

  it('renders nothing when nobody types', () => {
    expect(
      mount(TypingIndicator, { props: { names: [] } })
        .find('[data-testid="typing"]')
        .exists(),
    ).toBe(false)
  })
})

describe('ConversationRow', () => {
  const mountRow = (c: ConversationSummary, extra: Record<string, unknown> = {}) =>
    withRouter(ConversationRow, { conversation: c, active: false, ...extra })

  const last = {
    seq: 3,
    body: 'Bis später',
    senderId: 'u2',
    senderName: 'Ben',
    isMine: false,
    senderBlockedByMe: false,
    createdAt: '2026-11-26T09:00:00',
    status: null,
  }

  it('shows an unread badge that is also named for screen readers', async () => {
    const wrapper = await mountRow(conversation({ unreadCount: 3, lastMessage: last }))

    expect(wrapper.get('[data-testid="unread-badge"]').text()).toBe('3')
    // Der Name der Zeile besteht aus ihrem sichtbaren Text, die Zahl hat ihr Wort dabei.
    expect(wrapper.get('a').attributes('aria-label')).toBeUndefined()
    expect(wrapper.get('a').text()).toContain('ungelesen')
  })

  it('prefixes the sender in groups but not in private chats', async () => {
    expect((await mountRow(conversation({ lastMessage: last }))).text()).toContain(
      'Ben: Bis später',
    )
    expect(
      (await mountRow(conversation({ type: 'Direct', lastMessage: last }))).text(),
    ).not.toContain('Ben:')
  })

  it('marks muted conversations with a symbol and a word for assistive tech', async () => {
    const wrapper = await mountRow(
      conversation({ isMuted: true, unreadCount: 2, lastMessage: last }),
    )

    expect(wrapper.find('[aria-label="Stummgeschaltet"]').exists()).toBe(true)
    expect(wrapper.get('a').attributes('aria-label')).toBeUndefined()
  })

  it('marks quiet groups with text', async () => {
    expect(
      (await mountRow(conversation({ isQuiet: true }))).get('[data-testid="quiet"]').text(),
    ).toBe('Ruhig')
  })

  it('prefers typing over a draft over the last message', async () => {
    const wrapper = await mountRow(conversation({ lastMessage: last }), {
      draft: 'Entwurf Text',
      typing: ['Ben'],
    })
    expect(wrapper.get('[data-testid="row-typing"]').text()).toBe('Ben schreibt …')

    const draft = await mountRow(conversation({ lastMessage: last }), { draft: 'Entwurf Text' })
    expect(draft.get('[data-testid="draft"]').text()).toBe('Entwurf:')
    expect(draft.text()).toContain('Entwurf Text')
  })

  it('does not reveal the text of a blocked person in the preview', async () => {
    const wrapper = await mountRow(
      conversation({ lastMessage: { ...last, senderBlockedByMe: true } }),
    )

    expect(wrapper.text()).toContain('Nachricht einer blockierten Person')
    expect(wrapper.text()).not.toContain('Bis später')
  })

  it('shows the status of the own last message', async () => {
    const wrapper = await mountRow(
      conversation({ lastMessage: { ...last, isMine: true, status: 'Read' } }),
    )

    expect(wrapper.get('[data-testid="message-status"]').attributes('data-status')).toBe('Read')
    expect(wrapper.text()).toContain('Du: Bis später')
  })

  it('says so when there are no messages yet', async () => {
    expect((await mountRow(conversation())).text()).toContain('Noch keine Nachrichten')
  })

  it('marks the open conversation as current', async () => {
    expect(
      (await mountRow(conversation(), { active: true })).get('a').attributes('aria-current'),
    ).toBe('page')
  })
})

describe('ChatList', () => {
  async function mountList(
    conversations: ConversationSummary[],
    loaded = true,
    error: string | null = null,
  ) {
    const wrapper = await withRouter(ChatList)
    const chat = useChatStore()
    chat.conversations = conversations
    chat.listLoaded = loaded
    chat.listError = error
    await flushPromises()
    return wrapper
  }

  it('filters by unread, groups and private chats and counts the unread ones', async () => {
    const wrapper = await mountList([
      conversation({ id: 'a', title: 'Alpha', unreadCount: 2 }),
      conversation({ id: 'b', title: 'Beta' }),
      conversation({ id: 'c', title: 'Cleo', type: 'Direct', unreadCount: 1 }),
    ])

    expect(wrapper.text()).toContain('Alpha')
    expect(wrapper.get('[data-testid="filter-unread"]').text()).toContain('2')

    await wrapper.get('[data-testid="filter-unread"]').trigger('click')
    expect(wrapper.text()).toContain('Alpha')
    expect(wrapper.text()).toContain('Cleo')
    expect(wrapper.text()).not.toContain('Beta')

    await wrapper.get('[data-testid="filter-groups"]').trigger('click')
    expect(wrapper.text()).not.toContain('Cleo')

    await wrapper.get('[data-testid="filter-direct"]').trigger('click')
    expect(wrapper.text()).toContain('Cleo')
    expect(wrapper.text()).not.toContain('Alpha')
    expect(wrapper.get('[data-testid="filter-direct"]').attributes('aria-pressed')).toBe('true')
  })

  it('explains an empty list per filter', async () => {
    const wrapper = await mountList([])

    expect(wrapper.get('[data-testid="empty-list"]').text()).toContain('noch keine Unterhaltung')
    await wrapper.get('[data-testid="filter-unread"]').trigger('click')
    expect(wrapper.get('[data-testid="empty-list"]').text()).toBe('Alles gelesen.')
  })

  it('shows a skeleton while loading and an error with a retry when loading failed', async () => {
    expect((await mountList([], false)).find('[aria-label="Chats werden geladen"]').exists()).toBe(
      true,
    )

    const failed = await mountList([], false, 'Die Chats konnten nicht geladen werden.')
    expect(failed.text()).toContain('Die Chats konnten nicht geladen werden.')
    expect(failed.find('[data-testid="reload-list"]').exists()).toBe(true)
  })
})

describe('MessageList', () => {
  const items = [
    { kind: 'day' as const, key: 'd', label: 'Heute' },
    { kind: 'unread' as const, key: 'u' },
    { kind: 'message' as const, key: 'm1', message: message(), showName: true, showAvatar: true },
    {
      kind: 'local' as const,
      key: 'l1',
      message: {
        id: 'l1',
        body: 'Offen',
        createdAt: '2026-11-26T09:00:00',
        state: 'failed' as const,
        error: 'x',
      },
    },
  ]

  it('is a live log region named “Nachrichten” and renders every kind of entry', () => {
    const wrapper = mount(MessageList, {
      props: { items, group: true, hasMoreOlder: false, loadingOlder: false },
    })

    const log = wrapper.get('[role="log"]')
    expect(log.attributes('aria-live')).toBe('polite')
    expect(log.attributes('aria-label')).toBe('Nachrichten')
    expect(wrapper.text()).toContain('Heute')
    expect(wrapper.find('[data-testid="unread-divider"]').exists()).toBe(true)
    expect(wrapper.text()).toContain('Hallo')
    expect(wrapper.find('[data-testid="local-failed"]').exists()).toBe(true)
  })

  it('asks for older messages when scrolled to the top', async () => {
    const wrapper = mount(MessageList, {
      props: { items, group: false, hasMoreOlder: true, loadingOlder: false },
    })

    await wrapper.get('[data-testid="message-list"]').trigger('scroll')

    expect(wrapper.emitted('loadOlder')).toHaveLength(1)
  })

  it('does not ask again while loading or when nothing older exists', async () => {
    const loading = mount(MessageList, {
      props: { items, group: false, hasMoreOlder: true, loadingOlder: true },
    })
    const done = mount(MessageList, {
      props: { items, group: false, hasMoreOlder: false, loadingOlder: false },
    })

    await loading.get('[data-testid="message-list"]').trigger('scroll')
    await done.get('[data-testid="message-list"]').trigger('scroll')

    expect(loading.emitted('loadOlder')).toBeUndefined()
    expect(done.emitted('loadOlder')).toBeUndefined()
  })

  it('shows a hint while older messages load', () => {
    const wrapper = mount(MessageList, {
      props: { items, group: false, hasMoreOlder: true, loadingOlder: true },
    })

    expect(wrapper.text()).toContain('Ältere Nachrichten werden geladen')
  })
})

describe('ReceiptsDialog', () => {
  it('lists readers and people who only received the message, without timestamps', async () => {
    mocks.receipts.mockResolvedValue({
      seq: 4,
      readBy: [{ userId: 'a', displayName: 'Ben' }],
      deliveredOnly: [{ userId: 'b', displayName: 'Cleo' }],
      pendingCount: 2,
    })

    const wrapper = mount(ReceiptsDialog, {
      props: { conversationId: 'c1', seq: 4 },
      attachTo: document.body,
    })
    await flushPromises()

    expect(mocks.receipts).toHaveBeenCalledWith('c1', 4)
    const dialog = document.body.textContent ?? ''
    expect(dialog).toContain('Gelesen von 1')
    expect(dialog).toContain('Ben')
    expect(dialog).toContain('Cleo')
    expect(dialog).toContain('Noch nicht zugestellt: 2')
    wrapper.unmount()
  })

  it('shows an error when the receipts cannot be loaded', async () => {
    mocks.receipts.mockRejectedValue(new Error('offline'))

    const wrapper = mount(ReceiptsDialog, {
      props: { conversationId: 'c1', seq: 4 },
      attachTo: document.body,
    })
    await flushPromises()

    expect(document.body.querySelector('[role="alert"]')).toBeTruthy()
    wrapper.unmount()
  })

  it('stays closed without a message number', () => {
    const wrapper = mount(ReceiptsDialog, {
      props: { conversationId: 'c1', seq: null },
      attachTo: document.body,
    })

    expect(document.body.querySelector('[role="dialog"]')).toBeNull()
    wrapper.unmount()
  })
})
