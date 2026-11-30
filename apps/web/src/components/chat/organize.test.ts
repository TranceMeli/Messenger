import { AxiosError } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ChatMessageDto, ConversationSummary } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  list: vi.fn(),
  messages: vi.fn(),
  archive: vi.fn(),
  pin: vi.fn(),
  mute: vi.fn(),
  read: vi.fn(),
  handlers: null as null | {
    onMessageCreated: (e: unknown) => Promise<void>
    onConversationChanged: (e: unknown) => Promise<void>
  },
}))

vi.mock('@/services/api', () => ({
  api: {
    chat: {
      list: mocks.list,
      messages: mocks.messages,
      archive: mocks.archive,
      pin: mocks.pin,
      mute: mocks.mute,
      read: mocks.read,
    },
    blocks: { list: vi.fn().mockResolvedValue([]) },
  },
  apiClient: { refresh: vi.fn() },
}))
vi.mock('@weeoo/signalr-client', () => ({
  createChatConnection: (options: { handlers: typeof mocks.handlers }) => {
    mocks.handlers = options.handlers
    return { start: vi.fn(), stop: vi.fn(), typing: vi.fn(), delivered: vi.fn() }
  },
}))

import ChatList from './ChatList.vue'
import ChatPane from './ChatPane.vue'
import Composer from './Composer.vue'
import ConversationMenu from './ConversationMenu.vue'
import ConversationRow from './ConversationRow.vue'
import EmojiPicker from './EmojiPicker.vue'
import { clearDrafts } from '@/lib/drafts'
import { EMOJI_GROUPS } from '@/lib/emojis'
import { useAuthStore } from '@/stores/auth'
import { useChatStore } from '@/stores/chat'

const summary = (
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
  isArchived: false,
  pinnedAt: null,
  ...overrides,
})

const withLast = (seq = 2) => ({
  seq,
  body: 'Hallo',
  senderId: 'u2',
  senderName: 'Ben',
  isMine: false,
  senderBlockedByMe: false,
  createdAt: '2026-11-26T09:02:00',
  status: null,
})

const problem = (status: number, title = 'Fehler') =>
  new AxiosError('x', 'ERR', undefined, undefined, { status, data: { title } } as never)

async function setupStore(conversations: ConversationSummary[]) {
  setActivePinia(createPinia())
  useAuthStore().applyAuth({
    accessToken: 't',
    expiresIn: 900,
    user: { id: 'me', email: 'a@b.de', displayName: 'Ich' },
    deviceId: 'd',
  })
  mocks.list.mockResolvedValue({ conversations, totalUnread: 0 })
  mocks.messages.mockResolvedValue({ messages: [] as ChatMessageDto[], hasMore: false, lastSeq: 0 })
  const chat = useChatStore()
  await chat.connect()
  await chat.loadList()
  return chat
}

const router = () =>
  createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
  })

beforeEach(() => {
  vi.clearAllMocks()
  clearDrafts()
  vi.useFakeTimers()
  mocks.archive.mockResolvedValue(undefined)
  mocks.pin.mockResolvedValue(undefined)
  mocks.mute.mockResolvedValue(undefined)
  mocks.read.mockResolvedValue(undefined)
})
afterEach(() => vi.useRealTimers())

// ------------------------------------------------------------------------------------------------------------

describe('store: lists', () => {
  it('splits the conversations into pinned (oldest pin first), regular and archived', async () => {
    const chat = await setupStore([
      summary('a'),
      summary('b', { pinnedAt: '2026-11-26T09:05:00' }),
      summary('c', { pinnedAt: '2026-11-26T09:01:00' }),
      summary('d', { isArchived: true }),
      summary('e'),
    ])

    expect(chat.pinned.map((c) => c.id)).toEqual(['c', 'b'])
    expect(chat.regular.map((c) => c.id)).toEqual(['a', 'e'])
    expect(chat.archived.map((c) => c.id)).toEqual(['d'])
  })

  it('does not count archived chats for the badge', async () => {
    const chat = await setupStore([
      summary('a', { unreadCount: 2 }),
      summary('b', { unreadCount: 5, isArchived: true }),
      summary('c', { unreadCount: 3, isMuted: true }),
    ])

    expect(chat.totalUnread).toBe(2)
  })
})

describe('store: archive and pin', () => {
  it('archives at once, unpins, and keeps it when the server agrees', async () => {
    const chat = await setupStore([summary('a', { pinnedAt: '2026-11-26T09:01:00' })])

    const pending = chat.setArchived('a', true)

    expect(chat.summary('a')).toMatchObject({ isArchived: true, pinnedAt: null })
    await pending
    expect(mocks.archive).toHaveBeenCalledWith('a', true)
  })

  it('rolls archive and pin back when the server refuses', async () => {
    const chat = await setupStore([summary('a', { pinnedAt: '2026-11-26T09:01:00' })])
    mocks.archive.mockRejectedValue(problem(500))

    await expect(chat.setArchived('a', true)).rejects.toBeTruthy()

    expect(chat.summary('a')).toMatchObject({ isArchived: false, pinnedAt: '2026-11-26T09:01:00' })
  })

  it('pins at once and brings an archived chat back', async () => {
    const chat = await setupStore([summary('a', { isArchived: true })])

    const pending = chat.setPinned('a', true)

    expect(chat.summary('a')!.pinnedAt).not.toBeNull()
    expect(chat.summary('a')!.isArchived).toBe(false)
    await pending
    expect(mocks.pin).toHaveBeenCalledWith('a', true)
  })

  it('rolls a refused pin back, for example at the limit of three', async () => {
    const chat = await setupStore([summary('a', { isArchived: true })])
    mocks.pin.mockRejectedValue(problem(409, 'Du kannst höchstens 3 Chats anheften.'))

    await expect(chat.setPinned('a', true)).rejects.toBeTruthy()

    expect(chat.summary('a')).toMatchObject({ isArchived: true, pinnedAt: null })
  })

  it('unpins', async () => {
    const chat = await setupStore([summary('a', { pinnedAt: '2026-11-26T09:01:00' })])

    await chat.setPinned('a', false)

    expect(chat.summary('a')!.pinnedAt).toBeNull()
    expect(mocks.pin).toHaveBeenCalledWith('a', false)
  })

  it('ignores unknown conversations', async () => {
    const chat = await setupStore([summary('a')])

    await chat.setArchived('zzz', true)
    await chat.setPinned('zzz', true)

    expect(mocks.archive).not.toHaveBeenCalled()
    expect(mocks.pin).not.toHaveBeenCalled()
  })

  it('marks a chat as read without opening it, and restores the count on failure', async () => {
    const chat = await setupStore([
      summary('a', { unreadCount: 3, lastReadSeq: 1, lastMessage: withLast(4) }),
    ])
    mocks.read.mockRejectedValueOnce(problem(500))

    await expect(chat.markConversationRead('a')).rejects.toBeTruthy()
    expect(chat.summary('a')).toMatchObject({ unreadCount: 3, lastReadSeq: 1 })

    await chat.markConversationRead('a')
    expect(chat.summary('a')).toMatchObject({ unreadCount: 0, lastReadSeq: 4 })
    expect(mocks.read).toHaveBeenLastCalledWith('a', 4)
  })

  it('does nothing for a chat without unread messages', async () => {
    const chat = await setupStore([summary('a', { unreadCount: 0, lastMessage: withLast() })])

    await chat.markConversationRead('a')

    expect(mocks.read).not.toHaveBeenCalled()
  })
})

describe('store: new messages bring an archived chat back', () => {
  const event = (overrides: Record<string, unknown> = {}) => ({
    conversationId: 'a',
    messageId: 'm1',
    seq: 1,
    senderId: 'u2',
    senderName: 'Ben',
    body: 'Hallo',
    createdAt: '2026-11-26T09:10:00',
    ...overrides,
  })

  it('moves a chat out of the archive for a message from someone else', async () => {
    const chat = await setupStore([summary('a', { isArchived: true })])

    await mocks.handlers!.onMessageCreated(event())

    expect(chat.summary('a')!.isArchived).toBe(false)
  })

  it('keeps a muted chat in the archive', async () => {
    const chat = await setupStore([summary('a', { isArchived: true, isMuted: true })])

    await mocks.handlers!.onMessageCreated(event())

    expect(chat.summary('a')).toMatchObject({ isArchived: true, unreadCount: 1 })
  })

  it('keeps a chat archived when the sender is blocked', async () => {
    const chat = await setupStore([summary('a', { isArchived: true })])
    chat.blockedIds = new Set(['u2'])

    await mocks.handlers!.onMessageCreated(event())

    expect(chat.summary('a')!.isArchived).toBe(true)
  })

  it('brings the chat back when I write myself, even if it is muted', async () => {
    const chat = await setupStore([summary('a', { isArchived: true, isMuted: true })])

    await mocks.handlers!.onMessageCreated(event({ senderId: 'me', senderName: 'Ich' }))

    expect(chat.summary('a')!.isArchived).toBe(false)
  })

  it('reloads the list on „ListChanged“ so other devices follow', async () => {
    const chat = await setupStore([summary('a')])
    mocks.list.mockResolvedValue({
      conversations: [summary('a', { isArchived: true })],
      totalUnread: 0,
    })

    await mocks.handlers!.onConversationChanged({
      conversationId: 'a',
      groupId: null,
      reason: 'ListChanged',
    })

    expect(chat.summary('a')!.isArchived).toBe(true)
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('conversation menu', () => {
  async function mountMenu(
    c: ConversationSummary,
    others: ConversationSummary[] = [],
    variant: 'row' | 'header' = 'header',
  ) {
    const chat = await setupStore([c, ...others])
    const wrapper = mount(ConversationMenu, {
      props: { conversation: chat.summary(c.id)!, variant },
      attachTo: document.body,
    })
    await wrapper.get('[data-testid="conversation-menu"]').trigger('click')
    await flushPromises()
    return { wrapper, chat }
  }

  it('offers pinning, muting and archiving, and marking as read only with unread messages', async () => {
    const { wrapper } = await mountMenu(summary('a'))

    expect(wrapper.findAll('[role="menuitem"]').map((i) => i.attributes('data-testid'))).toEqual([
      'menu-pin',
      'menu-mute',
      'menu-archive',
    ])
    wrapper.unmount()
    const withUnread = await mountMenu(summary('b', { unreadCount: 2, lastMessage: withLast() }))
    expect(withUnread.wrapper.find('[data-testid="menu-read"]').exists()).toBe(true)
    withUnread.wrapper.unmount()
  })

  it('names the opposite action for what is already set', async () => {
    const { wrapper } = await mountMenu(
      summary('a', { pinnedAt: '2026-11-26T09:00:00', isMuted: true, isArchived: true }),
    )

    expect(wrapper.get('[data-testid="menu-pin"]').text()).toContain('Anheftung lösen')
    expect(wrapper.get('[data-testid="menu-mute"]').text()).toContain('Stummschaltung aufheben')
    expect(wrapper.get('[data-testid="menu-archive"]').text()).toContain('Aus dem Archiv holen')
    wrapper.unmount()
  })

  it('moves the focus into the menu, walks with arrow keys and closes with Escape back to the button', async () => {
    const { wrapper } = await mountMenu(summary('a'))
    const items = wrapper.findAll('[role="menuitem"]')

    expect(document.activeElement).toBe(items[0]!.element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'ArrowUp' })
    expect(document.activeElement).toBe(items[2]!.element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'Escape' })
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
    expect(document.activeElement).toBe(wrapper.get('[data-testid="conversation-menu"]').element)
    wrapper.unmount()
  })

  it('pins and tells what happened', async () => {
    const { wrapper } = await mountMenu(summary('a'))

    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    await flushPromises()

    expect(mocks.pin).toHaveBeenCalledWith('a', true)
    expect(wrapper.emitted('done')![0]![0]).toBe('Chat angeheftet')
    wrapper.unmount()
  })

  it('archives with an undo that brings the chat back', async () => {
    const { wrapper, chat } = await mountMenu(summary('a'))

    await wrapper.get('[data-testid="menu-archive"]').trigger('click')
    await flushPromises()
    const [message, undo] = wrapper.emitted('done')![0] as [string, () => void]
    expect(message).toBe('Chat archiviert')
    expect(chat.summary('a')!.isArchived).toBe(true)
    undo()
    await flushPromises()

    expect(chat.summary('a')!.isArchived).toBe(false)
    expect(mocks.archive).toHaveBeenLastCalledWith('a', false)
    wrapper.unmount()
  })

  it('offers no undo when bringing a chat back from the archive', async () => {
    const { wrapper } = await mountMenu(summary('a', { isArchived: true }))

    await wrapper.get('[data-testid="menu-archive"]').trigger('click')
    await flushPromises()

    expect(wrapper.emitted('done')![0]).toEqual(['Chat aus dem Archiv geholt', undefined])
    wrapper.unmount()
  })

  it('mutes and marks as read', async () => {
    const { wrapper } = await mountMenu(summary('a', { unreadCount: 2, lastMessage: withLast() }))

    await wrapper.get('[data-testid="menu-mute"]').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="conversation-menu"]').trigger('click')
    await wrapper.get('[data-testid="menu-read"]').trigger('click')
    await flushPromises()

    expect(mocks.mute).toHaveBeenCalledWith('a', true)
    expect(mocks.read).toHaveBeenCalledWith('a', 2)
    wrapper.unmount()
  })

  it('shows the message of the server when pinning is refused', async () => {
    mocks.pin.mockRejectedValue(
      problem(409, 'Du kannst höchstens 3 Chats anheften. Löse zuerst einen anderen.'),
    )
    const { wrapper } = await mountMenu(summary('a'))

    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    await flushPromises()

    expect(wrapper.emitted('error')![0]![0]).toContain('höchstens 3')
    wrapper.unmount()
  })

  it('disables pinning and says why when three chats are already pinned', async () => {
    const pins = ['x', 'y', 'z'].map((id, i) => summary(id, { pinnedAt: `2026-11-26T09:0${i}:00` }))
    const { wrapper } = await mountMenu(summary('a'), pins)

    expect(wrapper.get('[data-testid="menu-pin"]').attributes('aria-disabled')).toBe('true')
    expect(wrapper.get('[data-testid="pins-full"]').text()).toContain('schon 3')
    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    expect(mocks.pin).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('stays pinnable for an already pinned chat even when three are pinned', async () => {
    const pins = ['x', 'y'].map((id, i) => summary(id, { pinnedAt: `2026-11-26T09:0${i}:00` }))
    const { wrapper } = await mountMenu(summary('a', { pinnedAt: '2026-11-26T09:05:00' }), pins)

    expect(wrapper.get('[data-testid="menu-pin"]').attributes('aria-disabled')).toBe('false')
    wrapper.unmount()
  })
})

describe('conversation row: menu', () => {
  async function mountRow(c: ConversationSummary) {
    await setupStore([c])
    return mount(ConversationRow, {
      props: { conversation: useChatStore().summary(c.id)!, active: false },
      global: { plugins: [router()] },
      attachTo: document.body,
    })
  }

  it('opens the menu with a right click', async () => {
    const wrapper = await mountRow(summary('a'))

    await wrapper.get('div.group').trigger('contextmenu')
    await flushPromises()

    expect(wrapper.find('[role="menu"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('reports results through the store, which outlives the row', async () => {
    const wrapper = await mountRow(summary('a'))
    await wrapper.get('div.group').trigger('contextmenu')
    await flushPromises()

    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    await flushPromises()

    expect(useChatStore().listNotice?.message).toBe('Chat angeheftet')
    wrapper.unmount()
  })

  it('reports errors through the store as well', async () => {
    mocks.pin.mockRejectedValue(problem(409, 'Du kannst höchstens 3 Chats anheften.'))
    const wrapper = await mountRow(summary('a'))
    await wrapper.get('div.group').trigger('contextmenu')
    await flushPromises()

    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    await flushPromises()

    expect(useChatStore().listActionError).toContain('höchstens 3')
    wrapper.unmount()
  })

  it('keeps the link to the chat intact', async () => {
    const wrapper = await mountRow(summary('a'))

    expect(wrapper.get('[data-testid="conversation-a"]').attributes('href')).toBe('/chat/a')
    wrapper.unmount()
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('chat list', () => {
  async function mountList(conversations: ConversationSummary[]) {
    await setupStore(conversations)
    const wrapper = mount(ChatList, { global: { plugins: [router()] }, attachTo: document.body })
    await flushPromises()
    return wrapper
  }

  it('shows pinned chats above the rest with section headings', async () => {
    const wrapper = await mountList([
      summary('a'),
      summary('b', { pinnedAt: '2026-11-26T09:00:00' }),
    ])

    const pinned = wrapper.get('[data-testid="pinned-section"]')
    expect(pinned.text()).toContain('Angeheftet')
    expect(pinned.find('[data-testid="conversation-b"]').exists()).toBe(true)
    expect(wrapper.text()).toContain('Alle Chats')
    expect(wrapper.find('[data-testid="conversation-a"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('shows no section headings visually when nothing is pinned', async () => {
    const wrapper = await mountList([summary('a')])

    expect(wrapper.find('[data-testid="pinned-section"]').exists()).toBe(false)
    expect(wrapper.get('#all-title').classes()).toContain('sr-only')
    wrapper.unmount()
  })

  it('keeps archived chats out of the list and offers the archive with its count', async () => {
    const wrapper = await mountList([
      summary('a'),
      summary('b', { isArchived: true }),
      summary('c', { isArchived: true }),
    ])

    expect(wrapper.find('[data-testid="conversation-b"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="archive-count"]').text()).toBe('2')
    wrapper.unmount()
  })

  it('opens the archive with a hint and leaves it again', async () => {
    const wrapper = await mountList([summary('a'), summary('b', { isArchived: true })])

    await wrapper.get('[data-testid="open-archive"]').trigger('click')

    expect(wrapper.get('[data-testid="archive-note"]').text()).toContain('kommen zurück')
    expect(wrapper.find('[data-testid="conversation-b"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="conversation-a"]').exists()).toBe(false)
    await wrapper.get('[data-testid="close-archive"]').trigger('click')
    expect(wrapper.find('[data-testid="conversation-a"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('says when the archive is empty', async () => {
    const wrapper = await mountList([summary('a', { isArchived: true })])
    await wrapper.get('[data-testid="open-archive"]').trigger('click')
    const chat = useChatStore()
    chat.summary('a')!.isArchived = false
    await flushPromises()

    expect(wrapper.get('[data-testid="empty-archive"]').text()).toBe('Das Archiv ist leer.')
    wrapper.unmount()
  })

  it('says so when everything is archived instead of showing the empty-list text', async () => {
    const wrapper = await mountList([summary('a', { isArchived: true })])

    expect(wrapper.get('[data-testid="all-archived"]').text()).toBe(
      'Alle deine Chats sind im Archiv.',
    )
    expect(wrapper.find('[data-testid="empty-list"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('shows the archive entry only without a filter and counts only visible unread chats in the filter', async () => {
    const wrapper = await mountList([
      summary('a', { unreadCount: 1 }),
      summary('b', { unreadCount: 4, isArchived: true }),
    ])

    expect(wrapper.find('[data-testid="open-archive"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="filter-unread"]').text()).toContain('1')
    await wrapper.get('[data-testid="filter-unread"]').trigger('click')
    expect(wrapper.find('[data-testid="open-archive"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('applies the filters to pinned chats as well', async () => {
    const wrapper = await mountList([
      summary('a', { pinnedAt: '2026-11-26T09:00:00' }),
      summary('b', { type: 'Direct', groupId: null, pinnedAt: '2026-11-26T09:01:00' }),
    ])

    await wrapper.get('[data-testid="filter-direct"]').trigger('click')

    expect(wrapper.find('[data-testid="conversation-a"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="conversation-b"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('archives from the menu, shows a toast with undo, and the chat moves to the archive', async () => {
    const wrapper = await mountList([summary('a'), summary('b')])
    await wrapper
      .get('[data-testid="conversation-a"]')
      .element.parentElement!.dispatchEvent(
        new Event('contextmenu', { bubbles: true, cancelable: true }),
      )
    await flushPromises()

    await wrapper.get('[data-testid="menu-archive"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="conversation-a"]').exists()).toBe(false)
    expect(wrapper.get('[role="status"]').text()).toContain('Chat archiviert')
    expect(wrapper.text()).toContain('Rückgängig')
    const undo = wrapper.findAll('button').find((b) => b.text() === 'Rückgängig')!
    await undo.trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="conversation-a"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('shows the reason in the list when an action fails', async () => {
    mocks.pin.mockRejectedValue(
      problem(409, 'Du kannst höchstens 3 Chats anheften. Löse zuerst einen anderen.'),
    )
    const wrapper = await mountList([summary('a')])
    wrapper
      .get('[data-testid="conversation-a"]')
      .element.parentElement!.dispatchEvent(
        new Event('contextmenu', { bubbles: true, cancelable: true }),
      )
    await flushPromises()

    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="list-error"]').text()).toContain('höchstens 3')
    wrapper.unmount()
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('chat pane: header menu', () => {
  it('offers the same actions in the chat header, which is the way on touch devices', async () => {
    const pinia = createPinia()
    setActivePinia(pinia)
    useAuthStore().applyAuth({
      accessToken: 't',
      expiresIn: 900,
      user: { id: 'me', email: 'a@b.de', displayName: 'Ich' },
      deviceId: 'd',
    })
    mocks.messages.mockResolvedValue({ messages: [], hasMore: false, lastSeq: 0 })
    const r = router()
    await r.push('/chat/a')
    await r.isReady()
    const chat = useChatStore()
    chat.conversations = [summary('a')]
    chat.listLoaded = true
    const wrapper = mount(ChatPane, {
      props: { conversationId: 'a' },
      global: { plugins: [pinia, r] },
      attachTo: document.body,
    })
    await flushPromises()

    await wrapper.get('[data-testid="conversation-menu"]').trigger('click')
    await wrapper.get('[data-testid="menu-pin"]').trigger('click')
    await flushPromises()

    expect(mocks.pin).toHaveBeenCalledWith('a', true)
    expect(wrapper.get('[data-testid="report-notice"]').text()).toBe('Chat angeheftet')
    wrapper.unmount()
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('emoji picker', () => {
  it('shows named emojis of the first category and focuses the first one', async () => {
    const wrapper = mount(EmojiPicker, { attachTo: document.body })
    await flushPromises()

    const first = EMOJI_GROUPS[0]!.emojis[0]!
    expect(wrapper.get(`[data-testid="emoji-${first.char}"]`).attributes('aria-label')).toBe(
      first.name.de,
    )
    expect(document.activeElement).toBe(wrapper.get(`[data-testid="emoji-${first.char}"]`).element)
    wrapper.unmount()
  })

  it('gives every emoji a German name and no emoji appears twice', () => {
    const all = EMOJI_GROUPS.flatMap((g) => g.emojis)

    expect(all.every((e) => e.name.de.length > 1 && e.name.en.length > 1)).toBe(true)
    expect(new Set(all.map((e) => e.char)).size).toBe(all.length)
  })

  it('switches category with the tabs and marks the selected one', async () => {
    const wrapper = mount(EmojiPicker, { attachTo: document.body })

    await wrapper.get('[data-testid="emoji-tab-gestures"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="emoji-tab-gestures"]').attributes('aria-selected')).toBe(
      'true',
    )
    expect(wrapper.get('[data-testid="emoji-tab-faces"]').attributes('aria-selected')).toBe('false')
    expect(wrapper.find('[data-testid="emoji-👍"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="emoji-😀"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('emits the chosen emoji and closes with Escape', async () => {
    const wrapper = mount(EmojiPicker, { attachTo: document.body })

    await wrapper.get('[data-testid="emoji-😂"]').trigger('click')
    await wrapper.get('[data-testid="emoji-picker"]').trigger('keydown', { key: 'Escape' })

    expect(wrapper.emitted('pick')).toEqual([['😂']])
    expect(wrapper.emitted('close')).toHaveLength(1)
    wrapper.unmount()
  })

  it('moves through the grid with arrow keys, by one and by a row', async () => {
    const wrapper = mount(EmojiPicker, { attachTo: document.body })
    await flushPromises()
    const chars = EMOJI_GROUPS[0]!.emojis.map((e) => e.char)
    const grid = wrapper.get('[data-testid="emoji-grid"]')

    await grid.trigger('keydown', { key: 'ArrowRight' })
    expect(document.activeElement).toBe(wrapper.get(`[data-testid="emoji-${chars[1]}"]`).element)
    await grid.trigger('keydown', { key: 'ArrowDown' })
    expect(document.activeElement).toBe(wrapper.get(`[data-testid="emoji-${chars[7]}"]`).element)
    await grid.trigger('keydown', { key: 'ArrowUp' })
    await grid.trigger('keydown', { key: 'ArrowLeft' })
    await grid.trigger('keydown', { key: 'ArrowLeft' })
    expect(document.activeElement).toBe(wrapper.get(`[data-testid="emoji-${chars[0]}"]`).element)
    wrapper.unmount()
  })
})

describe('composer: emoji button', () => {
  const mountComposer = (props: Record<string, unknown> = {}) =>
    mount(Composer, { props: { conversationId: 'c1', ...props }, attachTo: document.body })

  it('opens and closes the picker and hands the focus back to the text field', async () => {
    const wrapper = mountComposer()

    await wrapper.get('[data-testid="emoji"]').trigger('click')
    expect(wrapper.find('[data-testid="emoji-picker"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="emoji"]').attributes('aria-expanded')).toBe('true')
    await wrapper.get('[data-testid="emoji-picker"]').trigger('keydown', { key: 'Escape' })
    await flushPromises()

    expect(wrapper.find('[data-testid="emoji-picker"]').exists()).toBe(false)
    expect(document.activeElement).toBe(wrapper.get('textarea').element)
    wrapper.unmount()
  })

  it('inserts at the cursor, not at the end, and puts the cursor behind it', async () => {
    const wrapper = mountComposer()
    const field = wrapper.get('textarea').element as HTMLTextAreaElement
    await wrapper.get('textarea').setValue('Hallo Welt')
    field.setSelectionRange(5, 5)

    await wrapper.get('[data-testid="emoji"]').trigger('click')
    await wrapper.get('[data-testid="emoji-😀"]').trigger('click')
    await flushPromises()

    expect(field.value).toBe('Hallo😀 Welt')
    expect(field.selectionStart).toBe(5 + '😀'.length)
    wrapper.unmount()
  })

  it('replaces a selection', async () => {
    const wrapper = mountComposer()
    const field = wrapper.get('textarea').element as HTMLTextAreaElement
    await wrapper.get('textarea').setValue('Hallo Welt')
    field.setSelectionRange(6, 10)

    await wrapper.get('[data-testid="emoji"]').trigger('click')
    await wrapper.get('[data-testid="emoji-😀"]').trigger('click')

    expect(field.value).toBe('Hallo 😀')
    wrapper.unmount()
  })

  it('keeps the picker open for more and reports typing and the draft like normal input', async () => {
    const wrapper = mountComposer()

    await wrapper.get('[data-testid="emoji"]').trigger('click')
    await wrapper.get('[data-testid="emoji-😀"]').trigger('click')
    await wrapper.get('[data-testid="emoji-😃"]').trigger('click')

    expect(wrapper.find('[data-testid="emoji-picker"]').exists()).toBe(true)
    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe('😀😃')
    expect(wrapper.emitted('typing')).toBeTruthy()
    expect(wrapper.get('[data-testid="send"]').attributes('disabled')).toBeUndefined()
    wrapper.unmount()
  })

  it('closes the attach menu when the picker opens and vice versa', async () => {
    const wrapper = mountComposer()

    await wrapper.get('[data-testid="attach"]').trigger('click')
    await wrapper.get('[data-testid="emoji"]').trigger('click')
    expect(wrapper.find('[data-testid="attach-image"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="emoji-picker"]').exists()).toBe(true)
    await wrapper.get('[data-testid="attach"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="emoji-picker"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="attach-image"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('is also there while editing a message', () => {
    const wrapper = mountComposer({ editing: { seq: 1, text: 'Alt' } })

    expect(wrapper.find('[data-testid="emoji"]').exists()).toBe(true)
    wrapper.unmount()
  })
})
