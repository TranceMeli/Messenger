import { AxiosError } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ChatMessageDto, ConversationSummary, ReplyPreview } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  messages: vi.fn(),
  send: vi.fn(),
  setReaction: vi.fn(),
  reactions: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    chat: {
      messages: mocks.messages,
      list: vi.fn(),
      send: mocks.send,
      setReaction: mocks.setReaction,
      reactions: mocks.reactions,
      read: vi.fn().mockResolvedValue(undefined),
    },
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

import ChatPane from './ChatPane.vue'
import Composer from './Composer.vue'
import MessageBubble from './MessageBubble.vue'
import MessageMenu from './MessageMenu.vue'
import ReactionChips from './ReactionChips.vue'
import ReactionsDialog from './ReactionsDialog.vue'
import ReplyQuote from './ReplyQuote.vue'
import { quoteOf } from '@/lib/chatFormat'
import { REACTION_EMOJIS } from '@/lib/reactions'
import { useAuthStore } from '@/stores/auth'
import { useChatStore } from '@/stores/chat'

const quote = (overrides: Partial<ReplyPreview> = {}): ReplyPreview => ({
  messageId: 'm1',
  seq: 1,
  senderId: 'u2',
  senderName: 'Ben',
  text: 'Wann treffen wir uns?',
  isDeleted: false,
  unavailable: false,
  senderBlockedByMe: false,
  ...overrides,
})

const message = (overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: 'm1',
  conversationId: 'c1',
  seq: 1,
  senderId: 'u2',
  senderName: 'Ben',
  body: 'Wann treffen wir uns?',
  createdAt: new Date(Date.now() - 120_000).toISOString().replace('Z', ''),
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

const problem = (status: number, title = 'Fehler') =>
  new AxiosError('x', 'ERR', undefined, undefined, { status, data: { title } } as never)

describe('quote helper', () => {
  it('flattens and shortens the text like the server does', () => {
    const q = quoteOf(message({ body: 'Zeile eins\n\n  Zeile   zwei ' + 'x'.repeat(200) }))

    expect(q.text.startsWith('Zeile eins Zeile zwei x')).toBe(true)
    expect(q.text).toHaveLength(140)
    expect(q.text.endsWith('…')).toBe(true)
    expect(q).toMatchObject({
      messageId: 'm1',
      seq: 1,
      senderName: 'Ben',
      isDeleted: false,
      unavailable: false,
    })
  })
})

describe('ReplyQuote', () => {
  it('shows name and text and jumps to the original on tap', async () => {
    const wrapper = mount(ReplyQuote, { props: { reply: quote() } })

    expect(wrapper.text()).toContain('Ben')
    expect(wrapper.get('[data-testid="reply-quote-text"]').text()).toBe('Wann treffen wir uns?')
    await wrapper.get('[data-testid="reply-quote"]').trigger('click')
    expect(wrapper.emitted('jump')).toEqual([[1]])
  })

  it('says „Du“ when the original is mine', () => {
    const wrapper = mount(ReplyQuote, {
      props: { reply: quote({ senderId: 'me', senderName: 'Ich' }), meId: 'me' },
    })

    expect(wrapper.text()).toContain('Du')
    expect(wrapper.text()).not.toContain('Ich')
  })

  it.each([
    [{ isDeleted: true, text: '' }, 'Nachricht gelöscht'],
    [{ unavailable: true, text: '', senderName: '' }, 'Ursprüngliche Nachricht nicht verfügbar'],
  ])('shows a note and no jump when there is nothing to show (%j)', async (overrides, note) => {
    const wrapper = mount(ReplyQuote, { props: { reply: quote(overrides) } })

    expect(wrapper.get('[data-testid="reply-quote-note"]').text()).toBe(note)
    expect(wrapper.find('button').exists()).toBe(false)
    await wrapper.get('[data-testid="reply-quote"]').trigger('click')
    expect(wrapper.emitted('jump')).toBeUndefined()
  })

  it('hides the text of a blocked sender but still lets the user jump to the collapsed original', async () => {
    const wrapper = mount(ReplyQuote, {
      props: { reply: quote({ senderBlockedByMe: true, text: '' }) },
    })

    expect(wrapper.get('[data-testid="reply-quote-note"]').text()).toBe(
      'Nachricht einer blockierten Person',
    )
    expect(wrapper.text()).not.toContain('Wann treffen wir uns?')
    await wrapper.get('[data-testid="reply-quote"]').trigger('click')
    expect(wrapper.emitted('jump')).toEqual([[1]])
  })

  it('never shows the name of an unavailable original', () => {
    const wrapper = mount(ReplyQuote, {
      props: { reply: quote({ unavailable: true, text: '', senderName: '' }) },
    })

    expect(wrapper.text()).not.toContain('Ben')
  })
})

describe('ReactionChips', () => {
  const reactions = [
    { emoji: '👍', count: 2, mine: true },
    { emoji: '🎉', count: 1, mine: false },
  ]

  it('shows counts, marks mine without relying on colour, and toggles on tap', async () => {
    const wrapper = mount(ReactionChips, { props: { reactions, interactive: true } })

    const mine = wrapper.get('[data-testid="reaction-👍"]')
    expect(mine.attributes('aria-pressed')).toBe('true')
    expect(mine.attributes('aria-label')).toBe('Daumen hoch, 2, von dir')
    expect(wrapper.get('[data-testid="reaction-🎉"]').attributes('aria-label')).toBe('Feiern, 1')
    await mine.trigger('click')
    expect(wrapper.emitted('toggle')).toEqual([['👍']])
  })

  it('is display only where reacting is not allowed', async () => {
    const wrapper = mount(ReactionChips, { props: { reactions, interactive: false } })

    expect(wrapper.get('[data-testid="reaction-👍"]').attributes('disabled')).toBeDefined()
  })
})

describe('menu: reactions and reply', () => {
  const open = async (props: Record<string, unknown>) => {
    const wrapper = mount(MessageMenu, {
      props: { text: 'x', senderName: 'Ben', ...props },
      attachTo: document.body,
    })
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()
    return wrapper
  }

  it('offers the six reactions and Antworten where interaction is allowed', async () => {
    const wrapper = await open({ canInteract: true })

    expect(wrapper.findAll('[data-testid^="react-"]')).toHaveLength(REACTION_EMOJIS.length)
    expect(wrapper.find('[data-testid="menu-reply"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('offers neither in a read-only chat', async () => {
    const wrapper = await open({ canInteract: false })

    expect(wrapper.find('[data-testid="reaction-bar"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="menu-reply"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('shows my reactions as checked, with names for screenreaders', async () => {
    const wrapper = await open({ canInteract: true, myReactions: ['❤️'] })

    expect(wrapper.get('[data-testid="react-❤️"]').attributes('aria-checked')).toBe('true')
    expect(wrapper.get('[data-testid="react-👍"]').attributes('aria-checked')).toBe('false')
    expect(wrapper.get('[data-testid="react-👍"]').attributes('aria-label')).toBe('Daumen hoch')
    wrapper.unmount()
  })

  it('emits react and closes, and emits reply', async () => {
    const wrapper = await open({ canInteract: true })

    await wrapper.get('[data-testid="react-🙏"]').trigger('click')
    expect(wrapper.emitted('react')).toEqual([['🙏']])
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await wrapper.get('[data-testid="menu-reply"]').trigger('click')
    expect(wrapper.emitted('reply')).toHaveLength(1)
    wrapper.unmount()
  })

  it('offers „Wer hat reagiert?“ only when there are reactions', async () => {
    const without = await open({ canInteract: true })
    expect(without.find('[data-testid="menu-reactions"]').exists()).toBe(false)
    without.unmount()
    const withReactions = await open({ canInteract: true, hasReactions: true })

    await withReactions.get('[data-testid="menu-reactions"]').trigger('click')

    expect(withReactions.emitted('reactions')).toHaveLength(1)
    withReactions.unmount()
  })

  it('lets arrow keys walk through the reaction bar as well', async () => {
    const wrapper = await open({ canInteract: true })
    const first = wrapper.get('[data-testid="react-👍"]').element

    expect(document.activeElement).toBe(first)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'ArrowDown' })
    expect(document.activeElement).toBe(wrapper.get('[data-testid="react-❤️"]').element)
    wrapper.unmount()
  })
})

describe('message bubble: quote and reactions', () => {
  const props = { showName: true, showAvatar: true, group: true, canInteract: true }

  it('shows the quote inside an answer and passes the jump on', async () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ seq: 5, replyTo: quote({ seq: 2 }) }) },
    })

    await wrapper.get('[data-testid="reply-quote"]').trigger('click')

    expect(wrapper.emitted('jump')).toEqual([[2]])
  })

  it('shows the quote on own messages as well, with Du for my own original', () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...props,
        meId: 'me',
        message: message({
          isMine: true,
          status: 'Sent',
          replyTo: quote({ senderId: 'me', senderName: 'Ich' }),
        }),
      },
    })

    expect(wrapper.get('[data-testid="reply-quote"]').text()).toContain('Du')
  })

  it('shows reaction chips under others and own messages', () => {
    const reactions = [{ emoji: '👍', count: 2, mine: false }]
    const others = mount(MessageBubble, { props: { ...props, message: message({ reactions }) } })
    const own = mount(MessageBubble, {
      props: { ...props, message: message({ isMine: true, status: 'Sent', reactions }) },
    })

    expect(others.find('[data-testid="reaction-👍"]').exists()).toBe(true)
    expect(own.find('[data-testid="reaction-👍"]').exists()).toBe(true)
  })

  it('has no chip row without reactions', () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ reactions: [] }) },
    })

    expect(wrapper.find('[data-testid="reactions"]').exists()).toBe(false)
  })

  it('forwards a tap on a chip with the sequence number', async () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...props,
        message: message({ seq: 8, reactions: [{ emoji: '🎉', count: 1, mine: false }] }),
      },
    })

    await wrapper.get('[data-testid="reaction-🎉"]').trigger('click')

    expect(wrapper.emitted('react')).toEqual([[8, '🎉']])
  })

  it('keeps chips as display only in a read-only chat', () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...props,
        canInteract: false,
        message: message({ reactions: [{ emoji: '👍', count: 1, mine: false }] }),
      },
    })

    expect(wrapper.get('[data-testid="reaction-👍"]').attributes('disabled')).toBeDefined()
  })

  it('shows no chips and no quote on a deleted message', () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...props,
        message: message({
          isDeleted: true,
          body: '',
          reactions: [{ emoji: '👍', count: 1, mine: false }],
          replyTo: quote(),
        }),
      },
    })

    expect(wrapper.find('[data-testid="reactions"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="reply-quote"]').exists()).toBe(false)
  })
})

describe('composer: reply bar', () => {
  const mountComposer = (props: Record<string, unknown> = {}) =>
    mount(Composer, { props: { conversationId: 'c1', ...props }, attachTo: document.body })

  it('shows who is answered and what, and cancels with the button and with Escape', async () => {
    const wrapper = mountComposer({ replyingTo: quote() })

    expect(wrapper.get('[data-testid="reply-bar"]').text()).toContain('Antwort an Ben')
    expect(wrapper.get('[data-testid="reply-bar"]').text()).toContain('Wann treffen wir uns?')
    await wrapper.get('[data-testid="cancel-reply"]').trigger('click')
    await wrapper.get('textarea').trigger('keydown', { key: 'Escape' })
    expect(wrapper.emitted('cancelReply')).toHaveLength(2)
    wrapper.unmount()
  })

  it('says „dich selbst“ when answering oneself', () => {
    const wrapper = mountComposer({
      replyingTo: quote({ senderId: 'me', senderName: 'Ich' }),
      meId: 'me',
    })

    expect(wrapper.get('[data-testid="reply-bar"]').text()).toContain('Antwort an dich selbst')
    wrapper.unmount()
  })

  it('focuses the field when a reply starts', async () => {
    const wrapper = mountComposer()

    await wrapper.setProps({ replyingTo: quote() })
    await flushPromises()

    expect(document.activeElement).toBe(wrapper.get('textarea').element)
    wrapper.unmount()
  })

  it('shows no reply bar while editing', () => {
    const wrapper = mountComposer({ replyingTo: quote(), editing: { seq: 3, text: 'Alt' } })

    expect(wrapper.find('[data-testid="reply-bar"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="edit-bar"]').exists()).toBe(true)
    wrapper.unmount()
  })
})

describe('reactions dialog', () => {
  it('lists people per emoji and names me „Du“', async () => {
    mocks.reactions.mockResolvedValue([
      {
        emoji: '👍',
        people: [
          { userId: 'me', displayName: 'Ich' },
          { userId: 'u2', displayName: 'Ben' },
        ],
      },
      { emoji: '🎉', people: [{ userId: 'u3', displayName: 'Dana' }] },
    ])
    const wrapper = mount(ReactionsDialog, {
      props: { conversationId: 'c1', seq: 4, meId: 'me' },
      attachTo: document.body,
    })
    await flushPromises()

    expect(mocks.reactions).toHaveBeenCalledWith('c1', 4)
    const groups = document.body.querySelectorAll('[data-testid="reaction-group"]')
    expect(groups).toHaveLength(2)
    expect(groups[0]!.textContent).toContain('Du')
    expect(groups[0]!.textContent).toContain('Ben')
    expect(groups[0]!.getAttribute('aria-label')).toBe('Daumen hoch, 2')
    wrapper.unmount()
  })

  it('says so when nobody reacted and shows server errors', async () => {
    mocks.reactions.mockResolvedValueOnce([])
    const wrapper = mount(ReactionsDialog, {
      props: { conversationId: 'c1', seq: 4 },
      attachTo: document.body,
    })
    await flushPromises()
    expect(document.body.querySelector('[data-testid="no-reactions"]')).not.toBeNull()
    mocks.reactions.mockRejectedValueOnce(problem(404, 'Nachricht nicht gefunden.'))

    await wrapper.setProps({ seq: 5 })
    await flushPromises()

    expect(document.body.querySelector('[role="alert"]')?.textContent).toContain('nicht gefunden')
    wrapper.unmount()
  })
})

describe('chat view: replying and reacting', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    Element.prototype.scrollIntoView = vi.fn()
  })

  async function mountPane(conversation: ConversationSummary, messages: ChatMessageDto[]) {
    const pinia = createPinia()
    setActivePinia(pinia)
    useAuthStore().applyAuth({
      accessToken: 't',
      expiresIn: 900,
      user: { id: 'me', email: 'a@b.de', displayName: 'Ich' },
      deviceId: 'd',
    })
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
    return { wrapper, chat }
  }

  const useMenu = async (wrapper: ReturnType<typeof mount>, seq: number, item: string) => {
    await wrapper
      .get(`[data-testid="message-${seq}"] [data-testid="message-menu"]`)
      .trigger('click')
    await flushPromises()
    await wrapper.get(`[data-testid="message-${seq}"] [data-testid="${item}"]`).trigger('click')
    await flushPromises()
  }

  it('answers a message: the bar appears, the send carries the id, and the bar disappears', async () => {
    mocks.send.mockResolvedValue(
      message({ seq: 2, isMine: true, status: 'Sent', body: 'Um 18 Uhr', replyTo: quote() }),
    )
    const { wrapper } = await mountPane(summary(), [message()])

    await useMenu(wrapper, 1, 'menu-reply')
    expect(wrapper.get('[data-testid="reply-bar"]').text()).toContain('Antwort an Ben')
    await wrapper.get('textarea').setValue('Um 18 Uhr')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.send).toHaveBeenCalledWith('c1', expect.any(String), 'Um 18 Uhr', 'm1')
    expect(wrapper.find('[data-testid="reply-bar"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="message-2"] [data-testid="reply-quote"]').text()).toContain(
      'Wann treffen wir uns?',
    )
    wrapper.unmount()
  })

  it('drops the reply with the cancel button without sending', async () => {
    const { wrapper } = await mountPane(summary(), [message()])

    await useMenu(wrapper, 1, 'menu-reply')
    await wrapper.get('[data-testid="cancel-reply"]').trigger('click')

    expect(wrapper.find('[data-testid="reply-bar"]').exists()).toBe(false)
    expect(mocks.send).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('reacts through the menu and shows the chip with the answer of the server', async () => {
    mocks.setReaction.mockResolvedValue([{ emoji: '🎉', count: 1, mine: true }])
    const { wrapper } = await mountPane(summary(), [message()])

    await useMenu(wrapper, 1, 'react-🎉')

    expect(mocks.setReaction).toHaveBeenCalledWith('c1', 1, '🎉', true)
    expect(
      wrapper
        .get('[data-testid="message-1"] [data-testid="reaction-🎉"]')
        .attributes('aria-pressed'),
    ).toBe('true')
    wrapper.unmount()
  })

  it('removes my reaction by tapping its chip', async () => {
    mocks.setReaction.mockResolvedValue([])
    const { wrapper } = await mountPane(summary(), [
      message({ reactions: [{ emoji: '👍', count: 1, mine: true }] }),
    ])

    await wrapper.get('[data-testid="reaction-👍"]').trigger('click')
    await flushPromises()

    expect(mocks.setReaction).toHaveBeenCalledWith('c1', 1, '👍', false)
    expect(wrapper.find('[data-testid="reaction-👍"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('shows the error and puts the chip back when reacting fails', async () => {
    mocks.setReaction.mockRejectedValue(
      problem(409, 'Auf eine gelöschte Nachricht lässt sich nicht reagieren.'),
    )
    const { wrapper } = await mountPane(summary(), [
      message({ reactions: [{ emoji: '👍', count: 1, mine: false }] }),
    ])

    await wrapper.get('[data-testid="reaction-👍"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="action-error"]').text()).toContain('gelöschte Nachricht')
    expect(wrapper.get('[data-testid="reaction-👍"]').text()).toContain('1')
    wrapper.unmount()
  })

  it('opens the list of who reacted', async () => {
    mocks.reactions.mockResolvedValue([
      { emoji: '👍', people: [{ userId: 'u3', displayName: 'Dana' }] },
    ])
    const { wrapper } = await mountPane(summary(), [
      message({ reactions: [{ emoji: '👍', count: 1, mine: false }] }),
    ])

    await useMenu(wrapper, 1, 'menu-reactions')

    expect(document.body.querySelector('[role="dialog"]')?.textContent).toContain('Dana')
    wrapper.unmount()
  })

  it('offers neither reply nor reactions in a read-only chat', async () => {
    const { wrapper } = await mountPane(summary({ canWrite: false }), [
      message({ reactions: [{ emoji: '👍', count: 1, mine: false }] }),
    ])

    await wrapper.get('[data-testid="message-1"] [data-testid="message-menu"]').trigger('click')

    expect(wrapper.find('[data-testid="menu-reply"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="reaction-bar"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="reaction-👍"]').attributes('disabled')).toBeDefined()
    wrapper.unmount()
  })

  it('jumps to the original of a quote and highlights it', async () => {
    const { wrapper } = await mountPane(summary(), [
      message(),
      message({ id: 'm2', seq: 2, body: 'Antwort', replyTo: quote() }),
    ])

    await wrapper.get('[data-testid="message-2"] [data-testid="reply-quote"]').trigger('click')
    await flushPromises()

    expect(Element.prototype.scrollIntoView).toHaveBeenCalled()
    expect(wrapper.get('[data-testid="message-1"]').classes()).toContain('ring-2')
    wrapper.unmount()
  })

  it('tells the user when the original cannot be found', async () => {
    const { wrapper } = await mountPane(summary(), [
      message({ id: 'm2', seq: 2, body: 'Antwort', replyTo: quote({ seq: 99 }) }),
    ])

    await wrapper.get('[data-testid="reply-quote"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="action-error"]').text()).toContain('nicht mehr verfügbar')
    wrapper.unmount()
  })
})
