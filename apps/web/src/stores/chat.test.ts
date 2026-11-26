import { createPinia, setActivePinia } from 'pinia'
import { AxiosError } from 'axios'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ChatMessageDto, ConversationSummary, MessageCreatedEvent } from '@weeoo/models'
import type { ChatHandlers } from '@weeoo/signalr-client'

const mocks = vi.hoisted(() => ({
  list: vi.fn(),
  messages: vi.fn(),
  send: vi.fn(),
  startDirect: vi.fn(),
  read: vi.fn(),
  mute: vi.fn(),
  blocks: vi.fn(),
  typing: vi.fn(),
  delivered: vi.fn(),
  start: vi.fn(),
  stop: vi.fn(),
  handlers: null as ChatHandlers | null,
}))

vi.mock('@/services/api', () => ({
  api: {
    chat: {
      list: mocks.list,
      messages: mocks.messages,
      send: mocks.send,
      startDirect: mocks.startDirect,
      read: mocks.read,
      mute: mocks.mute,
    },
    blocks: { list: mocks.blocks },
  },
  apiClient: { refresh: vi.fn() },
}))

vi.mock('@weeoo/signalr-client', () => ({
  createChatConnection: (options: { handlers: ChatHandlers }) => {
    mocks.handlers = options.handlers
    return {
      start: mocks.start,
      stop: mocks.stop,
      typing: mocks.typing,
      delivered: mocks.delivered,
      state: 'connected',
    }
  },
}))

import { useAuthStore } from './auth'
import { useChatStore } from './chat'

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

const dto = (seq: number, overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: `m${seq}`,
  conversationId: 'c1',
  seq,
  senderId: 'u2',
  senderName: 'Ben',
  body: `Nachricht ${seq}`,
  createdAt: `2026-11-26T09:0${seq}:00`,
  isMine: false,
  senderBlockedByMe: false,
  clientMessageId: null,
  status: null,
  readCount: null,
  recipientCount: null,
  ...overrides,
})

const event = (seq: number, overrides: Partial<MessageCreatedEvent> = {}): MessageCreatedEvent => ({
  conversationId: 'c1',
  messageId: `m${seq}`,
  seq,
  senderId: 'u2',
  senderName: 'Ben',
  body: `Nachricht ${seq}`,
  createdAt: `2026-11-26T09:0${seq}:00`,
  ...overrides,
})

const problem = (status: number) =>
  new AxiosError('x', 'ERR_BAD_REQUEST', undefined, undefined, {
    status,
    data: { title: 'Fehler' },
  } as never)

async function setup(
  conversations: ConversationSummary[] = [summary()],
  messages: ChatMessageDto[] = [],
) {
  setActivePinia(createPinia())
  useAuthStore().applyAuth({
    accessToken: 't',
    expiresIn: 900,
    user: { id: 'me', email: 'a@b.de', displayName: 'Ich' },
    deviceId: 'd',
  })
  mocks.list.mockResolvedValue({ conversations, totalUnread: 0 })
  mocks.messages.mockResolvedValue({ messages, hasMore: false, lastSeq: messages.at(-1)?.seq ?? 0 })
  mocks.blocks.mockResolvedValue([])
  const chat = useChatStore()
  await chat.connect()
  await chat.loadList()
  return chat
}

describe('chat store', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.useFakeTimers()
  })
  afterEach(() => vi.useRealTimers())

  describe('opening', () => {
    it('loads the newest page and marks the conversation as read', async () => {
      const chat = await setup(
        [summary({ unreadCount: 2, lastReadSeq: 1 })],
        [dto(1), dto(2), dto(3)],
      )
      mocks.read.mockResolvedValue(undefined)

      await chat.openConversation('c1')
      await vi.advanceTimersByTimeAsync(500)

      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2, 3])
      expect(chat.thread('c1').lastSeq).toBe(3)
      expect(mocks.read).toHaveBeenCalledWith('c1', 3)
      expect(chat.summary('c1')?.unreadCount).toBe(0)
    })

    it('remembers where the user had read so the divider can be placed', async () => {
      const chat = await setup(
        [summary({ lastReadSeq: 1, unreadCount: 2 })],
        [dto(1), dto(2), dto(3)],
      )

      await chat.openConversation('c1')

      expect(chat.firstUnreadSeq('c1')).toBe(2)
    })

    it('sets no divider for messages that arrive while the conversation is open', async () => {
      const chat = await setup([summary({ lastReadSeq: 1, unreadCount: 0 })], [dto(1)])
      await chat.openConversation('c1')
      expect(chat.firstUnreadSeq('c1')).toBeNull()

      await mocks.handlers!.onMessageCreated(event(2))

      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2])
      expect(chat.firstUnreadSeq('c1')).toBeNull()
    })

    it('shows an error and allows a retry when loading fails', async () => {
      const chat = await setup()
      mocks.messages.mockRejectedValueOnce(problem(500))

      await chat.openConversation('c1')

      expect(chat.thread('c1').error).toBeTruthy()
      expect(chat.thread('c1').loaded).toBe(false)
      await chat.loadLatest('c1')
      expect(chat.thread('c1').loaded).toBe(true)
    })

    it('pages back to older messages without duplicates', async () => {
      const chat = await setup([summary()], [dto(3), dto(4)])
      mocks.messages.mockResolvedValueOnce({
        messages: [dto(3), dto(4)],
        hasMore: true,
        lastSeq: 4,
      })
      await chat.openConversation('c1')
      mocks.messages.mockResolvedValueOnce({
        messages: [dto(1), dto(2)],
        hasMore: false,
        lastSeq: 4,
      })

      const added = await chat.loadOlder('c1')

      expect(added).toBe(2)
      expect(mocks.messages).toHaveBeenLastCalledWith('c1', { before: 3, limit: 50 })
      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2, 3, 4])
      expect(chat.thread('c1').hasMoreOlder).toBe(false)
    })
  })

  describe('sending', () => {
    it('shows the message at once as pending and replaces it with the confirmed one', async () => {
      const chat = await setup()
      await chat.openConversation('c1')
      let resolve!: (m: ChatMessageDto) => void
      mocks.send.mockReturnValue(new Promise<ChatMessageDto>((r) => (resolve = r)))

      const sending = chat.send('c1', '  Hallo  ')

      expect(chat.thread('c1').pending).toHaveLength(1)
      expect(chat.thread('c1').pending[0]).toMatchObject({ body: 'Hallo', state: 'pending' })
      const clientId = chat.thread('c1').pending[0]!.id
      resolve(
        dto(1, {
          isMine: true,
          senderId: 'me',
          clientMessageId: clientId,
          status: 'Sent',
          body: 'Hallo',
        }),
      )
      await sending

      expect(chat.thread('c1').pending).toHaveLength(0)
      expect(chat.thread('c1').messages.map((m) => m.body)).toEqual(['Hallo'])
    })

    it('sends nothing for blank text', async () => {
      const chat = await setup()

      await chat.send('c1', '   ')

      expect(mocks.send).not.toHaveBeenCalled()
    })

    it('keeps a failed message visible, explains why, and retries with the same id', async () => {
      const chat = await setup()
      await chat.openConversation('c1')
      mocks.send.mockRejectedValueOnce(new AxiosError('Network', 'ERR_NETWORK'))

      await chat.send('c1', 'Hallo')

      const failed = chat.thread('c1').pending[0]!
      expect(failed.state).toBe('failed')
      expect(failed.error).toBeTruthy()

      mocks.send.mockResolvedValueOnce(
        dto(1, { isMine: true, senderId: 'me', clientMessageId: failed.id }),
      )
      await chat.retry('c1', failed.id)

      expect(mocks.send).toHaveBeenLastCalledWith('c1', failed.id, 'Hallo')
      expect(mocks.send.mock.calls[0]![1]).toBe(failed.id)
      expect(chat.thread('c1').pending).toHaveLength(0)
      expect(chat.thread('c1').messages).toHaveLength(1)
    })

    it.each([
      [403, 'nicht mehr schreiben'],
      [404, 'nicht mehr verfügbar'],
      [429, 'zu schnell'],
    ])('explains a %i answer in plain words', async (status, text) => {
      const chat = await setup()
      await chat.openConversation('c1')
      mocks.send.mockRejectedValueOnce(problem(status))

      await chat.send('c1', 'Hallo')

      expect(chat.thread('c1').pending[0]!.error).toContain(text)
    })

    it('discards a failed message on request', async () => {
      const chat = await setup()
      await chat.openConversation('c1')
      mocks.send.mockRejectedValueOnce(problem(500))
      await chat.send('c1', 'Hallo')

      chat.discard('c1', chat.thread('c1').pending[0]!.id)

      expect(chat.thread('c1').pending).toHaveLength(0)
    })

    it('moves the conversation to the top of the list with the new last message', async () => {
      const chat = await setup([
        summary({ activityAt: '2026-11-26T08:00:00' }),
        summary({ id: 'c2', title: 'Anderer', activityAt: '2026-11-26T08:30:00' }),
      ])
      await chat.openConversation('c1')
      mocks.send.mockResolvedValueOnce(
        dto(1, { isMine: true, senderId: 'me', createdAt: '2026-11-26T09:00:00' }),
      )

      await chat.send('c1', 'Hallo')

      expect(chat.conversations.map((c) => c.id)).toEqual(['c1', 'c2'])
      expect(chat.summary('c1')?.lastMessage?.isMine).toBe(true)
    })
  })

  describe('real-time messages', () => {
    it('appends the next message directly', async () => {
      const chat = await setup([summary()], [dto(1), dto(2)])
      await chat.openConversation('c1')

      await mocks.handlers!.onMessageCreated(event(3))

      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2, 3])
      expect(mocks.messages).toHaveBeenCalledTimes(1)
    })

    it('ignores messages it already has', async () => {
      const chat = await setup([summary()], [dto(1), dto(2)])
      await chat.openConversation('c1')

      await mocks.handlers!.onMessageCreated(event(2))

      expect(chat.thread('c1').messages).toHaveLength(2)
    })

    it('catches up through the history when a message is missing', async () => {
      const chat = await setup([summary()], [dto(1), dto(2)])
      await chat.openConversation('c1')
      mocks.messages.mockResolvedValueOnce({
        messages: [dto(3), dto(4), dto(5)],
        hasMore: false,
        lastSeq: 5,
      })

      await mocks.handlers!.onMessageCreated(event(5))

      expect(mocks.messages).toHaveBeenLastCalledWith('c1', { afterSeq: 2, limit: 100 })
      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2, 3, 4, 5])
    })

    it('fetches its own messages from other devices instead of guessing their status', async () => {
      const chat = await setup([summary()], [dto(1)])
      await chat.openConversation('c1')
      mocks.messages.mockResolvedValueOnce({
        messages: [
          dto(2, { isMine: true, senderId: 'me', status: 'Sent', readCount: 0, recipientCount: 3 }),
        ],
        hasMore: false,
        lastSeq: 2,
      })

      await mocks.handlers!.onMessageCreated(event(2, { senderId: 'me' }))

      expect(chat.thread('c1').messages.at(-1)).toMatchObject({
        isMine: true,
        status: 'Sent',
        recipientCount: 3,
      })
    })

    it('counts an unread message in the list and tells the server it arrived', async () => {
      const chat = await setup([summary()])

      await mocks.handlers!.onMessageCreated(event(1))

      expect(chat.summary('c1')?.unreadCount).toBe(1)
      expect(chat.summary('c1')?.lastMessage?.body).toBe('Nachricht 1')
      expect(mocks.delivered).toHaveBeenCalledWith('c1', 1)
      expect(chat.totalUnread).toBe(1)
    })

    it('does not count messages of blocked people', async () => {
      const chat = await setup([summary()])
      mocks.blocks.mockResolvedValue([
        { userId: 'u2', displayName: 'Ben', blockedAt: '2026-11-26T08:00:00' },
      ])
      await mocks.handlers!.onConnected(false)

      await mocks.handlers!.onMessageCreated(event(1))

      expect(chat.summary('c1')?.unreadCount).toBe(0)
      expect(chat.summary('c1')?.lastMessage?.senderBlockedByMe).toBe(true)
    })

    it('does not count messages in the conversation the user is looking at, and reads them', async () => {
      const chat = await setup([summary()], [dto(1)])
      mocks.read.mockResolvedValue(undefined)
      await chat.openConversation('c1')

      await mocks.handlers!.onMessageCreated(event(2))
      await vi.advanceTimersByTimeAsync(500)

      expect(chat.summary('c1')?.unreadCount).toBe(0)
      expect(mocks.read).toHaveBeenLastCalledWith('c1', 2)
    })

    it('counts messages as unread while the user has scrolled up or the tab is hidden', async () => {
      const chat = await setup([summary()], [dto(1)])
      mocks.read.mockResolvedValue(undefined)
      await chat.openConversation('c1')
      chat.setAtBottom(false)

      await mocks.handlers!.onMessageCreated(event(2))
      expect(chat.summary('c1')?.unreadCount).toBe(1)

      chat.setAtBottom(true)
      chat.setVisible(false)
      await mocks.handlers!.onMessageCreated(event(3))
      expect(chat.summary('c1')?.unreadCount).toBe(2)
      expect(mocks.read).not.toHaveBeenCalledWith('c1', 3)
    })

    it('reads what arrived while the tab was hidden as soon as it is visible again', async () => {
      const chat = await setup([summary()], [dto(1)])
      mocks.read.mockResolvedValue(undefined)
      await chat.openConversation('c1')
      await vi.advanceTimersByTimeAsync(500)
      chat.setVisible(false)
      await mocks.handlers!.onMessageCreated(event(2))

      chat.setVisible(true)
      await vi.advanceTimersByTimeAsync(500)

      expect(mocks.read).toHaveBeenLastCalledWith('c1', 2)
      expect(chat.summary('c1')?.unreadCount).toBe(0)
    })

    it('reloads the list when a message comes for an unknown conversation', async () => {
      const chat = await setup([summary()])
      mocks.list.mockClear()

      await mocks.handlers!.onMessageCreated(event(1, { conversationId: 'neu' }))
      await vi.advanceTimersByTimeAsync(500)

      expect(mocks.list).toHaveBeenCalledTimes(1)
      expect(chat.conversations).toHaveLength(1)
    })

    it('excludes muted conversations from the badge total', async () => {
      const chat = await setup([
        summary({ unreadCount: 3, isMuted: true }),
        summary({ id: 'c2', unreadCount: 2 }),
      ])

      expect(chat.totalUnread).toBe(2)
    })
  })

  describe('status and typing', () => {
    it('refreshes the status of own unread-by-all messages after a status event', async () => {
      const chat = await setup(
        [summary()],
        [dto(1, { isMine: true, senderId: 'me', status: 'Sent', readCount: 0, recipientCount: 2 })],
      )
      await chat.openConversation('c1')
      mocks.messages.mockResolvedValueOnce({
        messages: [
          dto(1, { isMine: true, senderId: 'me', status: 'Read', readCount: 2, recipientCount: 2 }),
        ],
        hasMore: false,
        lastSeq: 1,
      })

      mocks.handlers!.onStatusChanged({
        conversationId: 'c1',
        readerId: 'u2',
        deliveredSeq: 1,
        readSeq: 1,
      })
      await vi.advanceTimersByTimeAsync(300)

      expect(mocks.messages).toHaveBeenLastCalledWith('c1', { afterSeq: 0, limit: 100 })
      expect(chat.thread('c1').messages[0]).toMatchObject({ status: 'Read', readCount: 2 })
    })

    it('shows who is typing for a few seconds and then forgets it', async () => {
      const chat = await setup()

      mocks.handlers!.onTyping({ conversationId: 'c1', userId: 'u2', displayName: 'Ben' })
      expect(chat.thread('c1').typing).toEqual({ u2: 'Ben' })

      await vi.advanceTimersByTimeAsync(5100)
      expect(chat.thread('c1').typing).toEqual({})
    })

    it('ignores typing by itself and by blocked people', async () => {
      const chat = await setup()
      mocks.blocks.mockResolvedValue([
        { userId: 'u3', displayName: 'X', blockedAt: '2026-11-26T08:00:00' },
      ])
      await mocks.handlers!.onConnected(false)

      mocks.handlers!.onTyping({ conversationId: 'c1', userId: 'me', displayName: 'Ich' })
      mocks.handlers!.onTyping({ conversationId: 'c1', userId: 'u3', displayName: 'X' })

      expect(chat.thread('c1').typing).toEqual({})
    })

    it('clears the typing hint of a conversation that is not open either', async () => {
      const chat = await setup([summary()])
      mocks.handlers!.onTyping({ conversationId: 'c1', userId: 'u2', displayName: 'Ben' })
      expect(chat.thread('c1').typing).toEqual({ u2: 'Ben' })

      await mocks.handlers!.onMessageCreated(event(1))

      expect(chat.thread('c1').typing).toEqual({})
    })

    it('clears the typing hint when the typist sends a message', async () => {
      const chat = await setup([summary()], [dto(1)])
      await chat.openConversation('c1')
      mocks.handlers!.onTyping({ conversationId: 'c1', userId: 'u2', displayName: 'Ben' })

      await mocks.handlers!.onMessageCreated(event(2))

      expect(chat.thread('c1').typing).toEqual({})
    })

    it('tells the server about typing at most every few seconds', async () => {
      const chat = await setup()

      chat.typing('c1')
      chat.typing('c1')
      expect(mocks.typing).toHaveBeenCalledTimes(1)

      await vi.advanceTimersByTimeAsync(3100)
      chat.typing('c1')
      expect(mocks.typing).toHaveBeenCalledTimes(2)
    })
  })

  describe('connection', () => {
    it('reloads the list after connecting and catches up the open conversation after a reconnect', async () => {
      const chat = await setup([summary()], [dto(1)])
      await chat.openConversation('c1')
      mocks.list.mockClear()
      mocks.messages.mockResolvedValueOnce({ messages: [dto(2)], hasMore: false, lastSeq: 2 })

      await mocks.handlers!.onConnected(true)

      expect(mocks.list).toHaveBeenCalledTimes(1)
      expect(mocks.messages).toHaveBeenLastCalledWith('c1', { afterSeq: 1, limit: 100 })
      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2])
    })

    it('keeps following pages while there are more after a long pause', async () => {
      const chat = await setup([summary()], [dto(1)])
      await chat.openConversation('c1')
      mocks.messages
        .mockResolvedValueOnce({ messages: [dto(2), dto(3)], hasMore: true, lastSeq: 4 })
        .mockResolvedValueOnce({ messages: [dto(4)], hasMore: false, lastSeq: 4 })

      await chat.catchUp('c1')

      expect(chat.thread('c1').messages.map((m) => m.seq)).toEqual([1, 2, 3, 4])
    })

    it('mirrors the connection state', async () => {
      const chat = await setup()

      mocks.handlers!.onStateChanged('reconnecting')

      expect(chat.connectionState).toBe('reconnecting')
    })

    it('connects only once', async () => {
      const chat = await setup()

      await chat.connect()

      expect(mocks.start).toHaveBeenCalledTimes(1)
    })
  })

  describe('losing access', () => {
    it('flags the open conversation when the reloaded list no longer contains it', async () => {
      const chat = await setup([summary()], [dto(1)])
      await chat.openConversation('c1')
      mocks.list.mockResolvedValue({ conversations: [], totalUnread: 0 })

      await mocks.handlers!.onConversationChanged({
        conversationId: 'c1',
        groupId: 'g1',
        reason: 'Revoked',
      })

      expect(chat.lostAccessTo).toBe('c1')
      expect(chat.threads['c1']).toBeUndefined()
    })

    it('does not flag anything for a change in another conversation', async () => {
      const chat = await setup([summary(), summary({ id: 'c2' })], [dto(1)])
      await chat.openConversation('c1')

      await mocks.handlers!.onConversationChanged({
        conversationId: 'c2',
        groupId: 'g2',
        reason: 'MembersChanged',
      })

      expect(chat.lostAccessTo).toBeNull()
    })
  })

  describe('private conversations', () => {
    it('starts the conversation, reloads the list so it appears, and returns its id', async () => {
      const chat = await setup([summary()])
      mocks.startDirect.mockResolvedValue('d1')
      mocks.list.mockResolvedValue({
        conversations: [summary(), summary({ id: 'd1', type: 'Direct', title: 'Pia' })],
        totalUnread: 0,
      })

      const id = await chat.startDirect('p')

      expect(mocks.startDirect).toHaveBeenCalledWith('p')
      expect(id).toBe('d1')
      expect(chat.summary('d1')?.title).toBe('Pia')
    })

    it('passes an error on and does not reload', async () => {
      const chat = await setup([summary()])
      mocks.list.mockClear()
      mocks.startDirect.mockRejectedValue(problem(404))

      await expect(chat.startDirect('p')).rejects.toBeTruthy()

      expect(mocks.list).not.toHaveBeenCalled()
    })
  })

  describe('muting', () => {
    it('mutes at once and rolls back when the server refuses', async () => {
      const chat = await setup()
      mocks.mute.mockRejectedValueOnce(problem(500))

      await expect(chat.setMuted('c1', true)).rejects.toBeTruthy()

      expect(chat.summary('c1')?.isMuted).toBe(false)
      mocks.mute.mockResolvedValueOnce(undefined)
      await chat.setMuted('c1', true)
      expect(chat.summary('c1')?.isMuted).toBe(true)
    })
  })

  describe('reset', () => {
    it('drops every conversation, thread and the connection on logout', async () => {
      const chat = await setup([summary()], [dto(1)])
      await chat.openConversation('c1')

      chat.reset()

      expect(chat.conversations).toEqual([])
      expect(Object.keys(chat.threads)).toEqual([])
      expect(chat.openId).toBeNull()
      expect(mocks.stop).toHaveBeenCalled()
    })
  })
})
