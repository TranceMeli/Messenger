import { AxiosError } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ChatMessageDto, ConversationSummary } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  messages: vi.fn(),
  editMessage: vi.fn(),
  deleteMessage: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    chat: {
      messages: mocks.messages,
      list: vi.fn(),
      editMessage: mocks.editMessage,
      deleteMessage: mocks.deleteMessage,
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
import ConversationRow from './ConversationRow.vue'
import MessageBubble from './MessageBubble.vue'
import MessageMenu from './MessageMenu.vue'
import { editMinutesLeft } from '@/lib/chatFormat'
import { useChatStore } from '@/stores/chat'

const minutesAgo = (n: number) => new Date(Date.now() - n * 60_000).toISOString().replace('Z', '')

const message = (overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: 'm1',
  conversationId: 'c1',
  seq: 1,
  senderId: 'u2',
  senderName: 'Ben',
  body: 'Hallo zusammen',
  createdAt: minutesAgo(2),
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

const bubbleProps = { showName: true, showAvatar: true, group: true }

describe('edit window helper', () => {
  it('counts the remaining minutes, rounded up, and is zero once closed', () => {
    const now = new Date('2026-11-26T09:20:00Z')

    expect(editMinutesLeft('2026-11-26T09:10:00', now)).toBe(5)
    expect(editMinutesLeft('2026-11-26T09:19:30', now)).toBe(15)
    expect(editMinutesLeft('2026-11-26T09:05:00', now)).toBe(0)
    expect(editMinutesLeft('2026-11-26T09:00:00', now)).toBe(0)
  })
})

describe('message bubble: edited and deleted', () => {
  it('marks an edited message of someone else and of me', () => {
    const others = mount(MessageBubble, {
      props: { ...bubbleProps, message: message({ editedAt: '2026-11-26T09:05:00' }) },
    })
    const mine = mount(MessageBubble, {
      props: {
        ...bubbleProps,
        message: message({ isMine: true, status: 'Sent', editedAt: '2026-11-26T09:05:00' }),
      },
    })

    expect(others.get('[data-testid="edited-mark"]').text()).toBe('bearbeitet')
    expect(mine.get('[data-testid="edited-mark"]').text()).toBe('bearbeitet')
  })

  it('has no mark for messages that were never edited', () => {
    const wrapper = mount(MessageBubble, { props: { ...bubbleProps, message: message() } })

    expect(wrapper.find('[data-testid="edited-mark"]').exists()).toBe(false)
  })

  it.each([
    [{ isDeleted: true, body: '' }, 'Diese Nachricht wurde gelöscht'],
    [{ isDeleted: true, body: '', isMine: true }, 'Du hast diese Nachricht gelöscht'],
    [
      { isDeleted: true, body: '', deletedByModeration: true },
      'Diese Nachricht wurde von der Moderation gelöscht',
    ],
    [
      { isDeleted: true, body: '', isMine: true, deletedByModeration: true },
      'Diese Nachricht wurde von der Moderation gelöscht',
    ],
  ])('shows a placeholder for a deleted message (%j)', (overrides, text) => {
    const wrapper = mount(MessageBubble, { props: { ...bubbleProps, message: message(overrides) } })

    expect(wrapper.get('[data-testid="deleted-message"]').text()).toBe(text)
    expect(wrapper.get('[data-testid="deleted-message"]').attributes('role')).toBe('status')
  })

  it('offers no menu on a deleted message', () => {
    const wrapper = mount(MessageBubble, {
      props: { ...bubbleProps, message: message({ isDeleted: true, body: '', isMine: true }) },
    })

    expect(wrapper.find('[data-testid="message-menu"]').exists()).toBe(false)
  })

  it('offers copy, edit and delete on own messages, and no report', async () => {
    const wrapper = mount(MessageBubble, {
      props: { ...bubbleProps, message: message({ isMine: true, status: 'Sent', seq: 4 }) },
      attachTo: document.body,
    })

    await wrapper.get('[data-testid="message-menu"]').trigger('click')

    expect(wrapper.find('[data-testid="menu-copy"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="menu-edit"]').text()).toContain('noch')
    expect(wrapper.find('[data-testid="menu-delete"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="menu-report"]').exists()).toBe(false)
    await wrapper.get('[data-testid="menu-edit"]').trigger('click')
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await wrapper.get('[data-testid="menu-delete"]').trigger('click')
    expect(wrapper.emitted('edit')).toEqual([[4]])
    expect(wrapper.emitted('delete')).toEqual([[4]])
    wrapper.unmount()
  })

  it('hides Bearbeiten once the edit window has closed', async () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...bubbleProps,
        message: message({ isMine: true, status: 'Sent', createdAt: minutesAgo(16) }),
      },
      attachTo: document.body,
    })

    await wrapper.get('[data-testid="message-menu"]').trigger('click')

    expect(wrapper.find('[data-testid="menu-edit"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="menu-delete"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('lets moderators delete messages of others, and members not', async () => {
    const moderator = mount(MessageBubble, {
      props: { ...bubbleProps, canDeleteForOthers: true, message: message({ seq: 9 }) },
      attachTo: document.body,
    })
    const member = mount(MessageBubble, {
      props: { ...bubbleProps, message: message({ seq: 9 }) },
      attachTo: document.body,
    })

    await moderator.get('[data-testid="message-menu"]').trigger('click')
    await member.get('[data-testid="message-menu"]').trigger('click')

    expect(moderator.get('[data-testid="menu-delete"]').text()).toContain('Moderation')
    expect(moderator.find('[data-testid="menu-report"]').exists()).toBe(true)
    expect(member.find('[data-testid="menu-delete"]').exists()).toBe(false)
    await moderator.get('[data-testid="menu-delete"]').trigger('click')
    expect(moderator.emitted('delete')).toEqual([[9]])
    moderator.unmount()
    member.unmount()
  })
})

describe('menu', () => {
  it('stays keyboard-operable: arrow keys move through the new entries and Escape closes', async () => {
    const wrapper = mount(MessageMenu, {
      props: { text: 'x', senderName: 'Ich', own: true, editMinutes: 5, canDelete: true },
      attachTo: document.body,
    })
    await wrapper.get('[data-testid="message-menu"]').trigger('click')
    await flushPromises()

    const items = wrapper.findAll('[role="menuitem"]')
    expect(items).toHaveLength(3)
    expect(document.activeElement).toBe(items[0]!.element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'ArrowUp' })
    expect(document.activeElement).toBe(items[2]!.element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'Escape' })
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
    wrapper.unmount()
  })
})

describe('composer: editing', () => {
  const mountComposer = (props: Record<string, unknown> = {}) =>
    mount(Composer, { props: { conversationId: 'c1', ...props }, attachTo: document.body })

  it('fills the field with the text and offers to save instead of send', async () => {
    const wrapper = mountComposer()
    await wrapper.setProps({ editing: { seq: 3, text: 'Alter Text' } })

    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe('Alter Text')
    expect(wrapper.get('[data-testid="edit-bar"]').text()).toContain('Nachricht bearbeiten')
    expect(wrapper.get('[data-testid="send"]').attributes('aria-label')).toBe('Änderung speichern')
    wrapper.unmount()
  })

  it('keeps Speichern disabled until the text really changed', async () => {
    const wrapper = mountComposer({ editing: { seq: 3, text: 'Alter Text' } })

    expect(wrapper.get('[data-testid="send"]').attributes('disabled')).toBeDefined()
    await wrapper.get('textarea').setValue('Neuer Text')
    expect(wrapper.get('[data-testid="send"]').attributes('disabled')).toBeUndefined()
    await wrapper.get('textarea').setValue('  Alter Text ')
    expect(wrapper.get('[data-testid="send"]').attributes('disabled')).toBeDefined()
    wrapper.unmount()
  })

  it('emits save with the trimmed text and never send', async () => {
    const wrapper = mountComposer({ editing: { seq: 3, text: 'Alter Text' } })

    await wrapper.get('textarea').setValue('  Neuer Text ')
    await wrapper.get('form').trigger('submit')

    expect(wrapper.emitted('save')).toEqual([['Neuer Text']])
    expect(wrapper.emitted('send')).toBeUndefined()
    wrapper.unmount()
  })

  it('cancels with Escape and with the button', async () => {
    const wrapper = mountComposer({ editing: { seq: 3, text: 'Alter Text' } })

    await wrapper.get('textarea').trigger('keydown', { key: 'Escape' })
    await wrapper.get('[data-testid="cancel-edit"]').trigger('click')

    expect(wrapper.emitted('cancelEdit')).toHaveLength(2)
    wrapper.unmount()
  })

  it('gives the unfinished draft back after editing', async () => {
    const wrapper = mountComposer()
    await wrapper.get('textarea').setValue('Halb fertige neue Nachricht')

    await wrapper.setProps({ editing: { seq: 3, text: 'Alter Text' } })
    await wrapper.setProps({ editing: null })

    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe(
      'Halb fertige neue Nachricht',
    )
    wrapper.unmount()
  })

  it('does not report typing while editing', async () => {
    const wrapper = mountComposer({ editing: { seq: 3, text: 'Alter Text' } })

    await wrapper.get('textarea').setValue('Alter Text!')

    expect(wrapper.emitted('typing')).toBeUndefined()
    wrapper.unmount()
  })
})

describe('conversation row: preview of a deleted last message', () => {
  const row = (last: Partial<NonNullable<ConversationSummary['lastMessage']>>) => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
    })
    return mount(ConversationRow, {
      props: {
        active: false,
        conversation: summary({
          lastMessage: {
            seq: 1,
            body: '',
            senderId: 'u2',
            senderName: 'Ben',
            isMine: false,
            senderBlockedByMe: false,
            createdAt: '2026-11-26T09:00:00',
            status: null,
            ...last,
          },
        }),
      },
      global: { plugins: [router, createPinia()] },
    })
  }

  it('does not show text, only that it was deleted', () => {
    expect(row({ isDeleted: true }).text()).toContain('Ben: Nachricht gelöscht')
  })

  it('names the moderation', () => {
    expect(row({ isDeleted: true, deletedByModeration: true }).text()).toContain(
      'Nachricht von der Moderation gelöscht',
    )
  })
})

describe('chat view: editing and deleting', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  async function mountPane(conversation: ConversationSummary, messages: ChatMessageDto[]) {
    const pinia = createPinia()
    const { setActivePinia } = await import('pinia')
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
    return { wrapper, chat }
  }

  const openMenu = async (wrapper: ReturnType<typeof mount>, seq: number, item: string) => {
    await wrapper
      .get(`[data-testid="message-${seq}"] [data-testid="message-menu"]`)
      .trigger('click')
    await flushPromises()
    await wrapper.get(`[data-testid="message-${seq}"] [data-testid="${item}"]`).trigger('click')
    await flushPromises()
  }

  it('edits an own message through the composer and shows the new text with the mark', async () => {
    mocks.editMessage.mockResolvedValue(
      message({ isMine: true, status: 'Sent', body: 'Neu', editedAt: '2026-11-26T09:05:00' }),
    )
    const { wrapper } = await mountPane(summary(), [
      message({ isMine: true, status: 'Sent', body: 'Alt' }),
    ])

    await openMenu(wrapper, 1, 'menu-edit')
    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe('Alt')
    await wrapper.get('textarea').setValue('Neu')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.editMessage).toHaveBeenCalledWith('c1', 1, 'Neu')
    expect(wrapper.get('[data-testid="message-1"]').text()).toContain('Neu')
    expect(wrapper.find('[data-testid="edited-mark"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="edit-bar"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('shows the server reason and keeps the text when the window has closed', async () => {
    mocks.editMessage.mockRejectedValue(
      problem(409, 'Du kannst eine Nachricht nur 15 Minuten lang bearbeiten.'),
    )
    const { wrapper } = await mountPane(summary(), [
      message({ isMine: true, status: 'Sent', body: 'Alt' }),
    ])

    await openMenu(wrapper, 1, 'menu-edit')
    await wrapper.get('textarea').setValue('Neu')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(wrapper.get('[data-testid="action-error"]').text()).toContain('15 Minuten')
    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe('Neu')
    wrapper.unmount()
  })

  it('cancels editing without calling the server', async () => {
    const { wrapper } = await mountPane(summary(), [
      message({ isMine: true, status: 'Sent', body: 'Alt' }),
    ])

    await openMenu(wrapper, 1, 'menu-edit')
    await wrapper.get('[data-testid="cancel-edit"]').trigger('click')

    expect(mocks.editMessage).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="edit-bar"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('asks before deleting for everyone, then replaces the message with the placeholder', async () => {
    mocks.deleteMessage.mockResolvedValue(undefined)
    const { wrapper } = await mountPane(summary(), [
      message({ isMine: true, status: 'Sent', body: 'Weg damit' }),
    ])

    await openMenu(wrapper, 1, 'menu-delete')
    expect(mocks.deleteMessage).not.toHaveBeenCalled()
    expect(document.body.querySelector('[role="dialog"]')?.textContent).toContain(
      'Für alle löschen?',
    )
    ;(document.body.querySelector('[data-testid="confirm-delete"]') as HTMLElement).click()
    await flushPromises()

    expect(mocks.deleteMessage).toHaveBeenCalledWith('c1', 1)
    expect(wrapper.get('[data-testid="deleted-message"]').text()).toBe(
      'Du hast diese Nachricht gelöscht',
    )
    expect(document.body.querySelector('[role="dialog"]')).toBeNull()
    wrapper.unmount()
  })

  it('does nothing when the confirmation is declined', async () => {
    const { wrapper } = await mountPane(summary(), [message({ isMine: true, status: 'Sent' })])

    await openMenu(wrapper, 1, 'menu-delete')
    document.body.querySelector<HTMLElement>('[role="dialog"] button')!.click()
    await flushPromises()

    expect(mocks.deleteMessage).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="deleted-message"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('lets a moderator delete a members message and names the moderation in the dialog', async () => {
    mocks.deleteMessage.mockResolvedValue(undefined)
    const { wrapper } = await mountPane(summary({ canDeleteForOthers: true }), [
      message({ body: 'Unpassend' }),
    ])

    await openMenu(wrapper, 1, 'menu-delete')
    expect(document.body.querySelector('[role="dialog"]')?.textContent).toContain(
      'Als Moderation löschen?',
    )
    ;(document.body.querySelector('[data-testid="confirm-delete"]') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.get('[data-testid="deleted-message"]').text()).toBe(
      'Diese Nachricht wurde von der Moderation gelöscht',
    )
    wrapper.unmount()
  })

  it('shows the reason when the server refuses the deletion', async () => {
    mocks.deleteMessage.mockRejectedValue(problem(403, 'Du darfst diese Nachricht nicht löschen.'))
    const { wrapper } = await mountPane(summary({ canDeleteForOthers: true }), [
      message({ body: 'Vom Admin' }),
    ])

    await openMenu(wrapper, 1, 'menu-delete')
    ;(document.body.querySelector('[data-testid="confirm-delete"]') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.get('[data-testid="action-error"]').text()).toContain('nicht löschen')
    expect(wrapper.find('[data-testid="deleted-message"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('offers no delete for other peoples messages to ordinary members', async () => {
    const { wrapper } = await mountPane(summary(), [message()])

    await wrapper.get('[data-testid="message-1"] [data-testid="message-menu"]').trigger('click')

    expect(wrapper.find('[data-testid="menu-delete"]').exists()).toBe(false)
    wrapper.unmount()
  })
})
