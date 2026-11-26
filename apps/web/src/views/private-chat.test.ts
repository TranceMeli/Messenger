import { AxiosError } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { ConversationSummary, GroupDetail, GroupMember } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  detail: vi.fn(),
  blocked: vi.fn(),
  startDirect: vi.fn(),
  list: vi.fn(),
  messages: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    groups: { detail: mocks.detail },
    blocks: { list: mocks.blocked },
    chat: { startDirect: mocks.startDirect, list: mocks.list, messages: mocks.messages },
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

import ChatPane from '@/components/chat/ChatPane.vue'
import { useChatStore } from '@/stores/chat'
import GroupDetailView from './GroupDetailView.vue'

const member = (overrides: Partial<GroupMember>): GroupMember => ({
  userId: 'u',
  displayName: 'Name',
  role: 'Member',
  joinedAt: '2026-11-25T10:00:00',
  isMe: false,
  bio: null,
  language: null,
  timeZone: null,
  ...overrides,
})

const detail: GroupDetail = {
  id: 'g1',
  name: 'Zeichnen & Musik',
  description: null,
  topic: 'Creativity',
  memberCount: 2,
  seeksMembers: false,
  createdAt: '2026-11-25T10:00:00',
  interests: [],
  myRole: 'Member',
  permissions: ['ViewGroup'],
  members: [
    member({ userId: 'me', displayName: 'Ich', isMe: true }),
    member({ userId: 'p', displayName: 'Pia' }),
  ],
}

const conversation = (overrides: Partial<ConversationSummary> = {}): ConversationSummary => ({
  id: 'd1',
  type: 'Direct',
  title: 'Pia',
  groupId: null,
  otherUserId: 'p',
  topic: null,
  lastMessage: null,
  unreadCount: 0,
  isMuted: false,
  canWrite: true,
  isQuiet: false,
  activityAt: '2026-11-26T09:00:00',
  lastReadSeq: 0,
  sharedGroupName: 'Zeichnen & Musik',
  ...overrides,
})

const problem = (status: number, title: string) =>
  new AxiosError('x', 'ERR_BAD_REQUEST', undefined, undefined, { status, data: { title } } as never)

async function mountDetail() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/groups', component: { template: '<p />' } },
      { path: '/groups/:id', component: GroupDetailView },
      { path: '/chat/:id', component: { template: '<p />' } },
    ],
  })
  await router.push('/groups/g1')
  await router.isReady()
  const wrapper = mount(GroupDetailView, { global: { plugins: [pinia, router] } })
  await flushPromises()
  return { wrapper, router }
}

describe('writing to a member', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.detail.mockResolvedValue(detail)
    mocks.blocked.mockResolvedValue([])
    mocks.list.mockResolvedValue({ conversations: [conversation()], totalUnread: 0 })
  })

  it('offers “Nachricht schreiben” for others but not for yourself', async () => {
    const { wrapper } = await mountDetail()

    expect(wrapper.find('[data-testid="member-p"] [data-testid="write-message"]').exists()).toBe(
      true,
    )
    expect(wrapper.find('[data-testid="member-me"] [data-testid="write-message"]').exists()).toBe(
      false,
    )
  })

  it('hides it for people the user has blocked', async () => {
    mocks.blocked.mockResolvedValue([
      { userId: 'p', displayName: 'Pia', blockedAt: '2026-11-26T08:00:00' },
    ])

    const { wrapper } = await mountDetail()

    expect(wrapper.find('[data-testid="member-p"] [data-testid="write-message"]').exists()).toBe(
      false,
    )
  })

  it('opens or creates the private conversation and goes to it', async () => {
    mocks.startDirect.mockResolvedValue('d1')
    const { wrapper, router } = await mountDetail()

    await wrapper.get('[data-testid="member-p"] [data-testid="write-message"]').trigger('click')
    await flushPromises()

    expect(mocks.startDirect).toHaveBeenCalledWith('p')
    expect(router.currentRoute.value.fullPath).toBe('/chat/d1')
    expect(mocks.list).toHaveBeenCalled()
  })

  it('shows the server message and stays on the page when it is refused', async () => {
    mocks.startDirect.mockRejectedValue(problem(404, 'Diese Person wurde nicht gefunden.'))
    const { wrapper, router } = await mountDetail()

    await wrapper.get('[data-testid="member-p"] [data-testid="write-message"]').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Diese Person wurde nicht gefunden.')
    expect(router.currentRoute.value.fullPath).toBe('/groups/g1')
  })
})

describe('private chat pane', () => {
  async function mountPane(summary: ConversationSummary) {
    const pinia = createPinia()
    setActivePinia(pinia)
    mocks.messages.mockResolvedValue({ messages: [], hasMore: false, lastSeq: 0 })
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
    })
    await router.push('/chat/d1')
    await router.isReady()
    const chat = useChatStore()
    chat.conversations = [summary]
    chat.listLoaded = true
    const wrapper = mount(ChatPane, {
      props: { conversationId: 'd1' },
      global: { plugins: [pinia, router] },
    })
    await flushPromises()
    return wrapper
  }

  beforeEach(() => vi.clearAllMocks())

  it('names the shared group in the header and in the empty chat', async () => {
    const wrapper = await mountPane(conversation())

    expect(wrapper.get('[data-testid="chat-subtitle"]').text()).toContain(
      'Gemeinsame Gruppe: Zeichnen & Musik',
    )
    expect(wrapper.get('[data-testid="shared-group"]').text()).toContain(
      'Ihr kennt euch aus „Zeichnen & Musik“',
    )
  })

  it('falls back to “Privater Chat” when no group is shared any more', async () => {
    const wrapper = await mountPane(conversation({ sharedGroupName: null, canWrite: false }))

    expect(wrapper.get('[data-testid="chat-subtitle"]').text()).toContain('Nur lesen')
    expect(wrapper.find('[data-testid="shared-group"]').exists()).toBe(false)
  })

  it('replaces the composer with a neutral notice when writing is no longer possible', async () => {
    const wrapper = await mountPane(conversation({ canWrite: false }))

    expect(wrapper.find('[data-testid="composer"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="read-only"]').text()).toContain(
      'Du kannst hier nicht mehr schreiben',
    )
    // Der Hinweis nennt keinen Grund, auch nicht „blockiert“.
    expect(wrapper.get('[data-testid="read-only"]').text()).not.toMatch(/blockiert|Gruppe/i)
    expect(wrapper.find('[data-testid="say-hello"]').exists()).toBe(false)
  })

  it('offers the composer and “Hallo sagen” while writing is possible', async () => {
    const wrapper = await mountPane(conversation())

    expect(wrapper.find('[data-testid="composer"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="say-hello"]').exists()).toBe(true)
  })
})
