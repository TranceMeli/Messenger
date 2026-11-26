import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { GroupSummary, MatchingStatus } from '@weeoo/models'

const mocks = vi.hoisted(() => ({ status: vi.fn(), mine: vi.fn() }))

vi.mock('@/services/api', () => ({
  api: { matching: { status: mocks.status }, groups: { mine: mocks.mine } },
  apiClient: { refresh: vi.fn() },
}))

import GroupsView from './GroupsView.vue'
import HomeView from './HomeView.vue'
import { useAuthStore } from '@/stores/auth'

const waiting = (lastCheckedAt: string | null = null): MatchingStatus => ({
  state: 'Waiting',
  waitingSince: '2026-11-25T10:00:00',
  lastCheckedAt,
  groupCount: 0,
})

const inGroup: MatchingStatus = {
  state: 'InGroup',
  waitingSince: null,
  lastCheckedAt: null,
  groupCount: 1,
}

const group: GroupSummary = {
  id: 'g1',
  name: 'Zeichnen & Musik',
  topic: 'Creativity',
  status: 'Active',
  memberCount: 4,
  role: 'Admin',
  isMuted: false,
  seeksMembers: false,
  joinedAt: '2026-11-25T10:05:00',
  interests: ['Zeichnen', 'Musik'],
  reasons: [
    { code: 'shared_interests', items: ['Zeichnen', 'Musik'] },
    { code: 'shared_goals', items: ['Gemeinsame Projekte'] },
    { code: 'does_not_exist', items: [] },
  ],
}

async function mountView(component: object) {
  const pinia = createPinia()
  setActivePinia(pinia)
  useAuthStore().applyAuth({
    accessToken: 't',
    expiresIn: 900,
    user: { id: '1', email: 'a@b.de', displayName: 'Mel' },
    deviceId: 'd',
  })
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component },
      { path: '/groups', component: { template: '<p>Gruppen</p>' } },
      { path: '/profile', component: { template: '<p>Profil</p>' } },
      { path: '/onboarding/interests', component: { template: '<p>Interessen</p>' } },
    ],
  })
  await router.push('/')
  await router.isReady()
  const wrapper = mount(component, { global: { plugins: [pinia, router] } })
  await flushPromises()
  return wrapper
}

describe('HomeView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.mine.mockResolvedValue([])
  })
  afterEach(() => vi.useRealTimers())

  it('shows the waiting state with progress while no group exists', async () => {
    mocks.status.mockResolvedValue(waiting())

    const wrapper = await mountView(HomeView)

    expect(wrapper.get('[data-testid="matching-status"]').text()).toContain('Wird gesucht')
    expect(wrapper.text()).toContain('Wir suchen eine passende Gruppe für dich.')
    expect(wrapper.get('[data-testid="last-checked"]').text()).toContain('Noch nicht geprüft')
    expect(wrapper.find('[data-testid="group-summary"]').exists()).toBe(false)
  })

  it('shows when the job last checked', async () => {
    mocks.status.mockResolvedValue(waiting(new Date(Date.now() - 3 * 60_000).toISOString()))

    const wrapper = await mountView(HomeView)

    expect(wrapper.get('[data-testid="last-checked"]').text()).toContain(
      'Zuletzt geprüft vor 3 Min.',
    )
  })

  it('shows the groups once the user has been assigned', async () => {
    mocks.status.mockResolvedValue(inGroup)
    mocks.mine.mockResolvedValue([group])

    const wrapper = await mountView(HomeView)

    expect(wrapper.get('[data-testid="group-summary"]').text()).toContain('Zeichnen & Musik')
    expect(wrapper.text()).toContain('Du bist in einer Gruppe.')
    expect(wrapper.find('[data-testid="matching-status"]').exists()).toBe(false)
  })

  it('turns the waiting card into the group without a reload once the job has assigned the user', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    mocks.status.mockResolvedValueOnce(waiting()).mockResolvedValue(inGroup)
    mocks.mine.mockResolvedValue([group])
    const wrapper = await mountView(HomeView)
    expect(wrapper.find('[data-testid="matching-status"]').exists()).toBe(true)

    await vi.advanceTimersByTimeAsync(16_000)
    await flushPromises()

    expect(wrapper.find('[data-testid="matching-status"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="group-summary"]').text()).toContain('Zeichnen & Musik')
  })

  it('stops asking once the user has a group', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    mocks.status.mockResolvedValueOnce(waiting()).mockResolvedValue(inGroup)
    mocks.mine.mockResolvedValue([group])
    await mountView(HomeView)

    await vi.advanceTimersByTimeAsync(16_000)
    const calls = mocks.status.mock.calls.length
    await vi.advanceTimersByTimeAsync(60_000)

    expect(mocks.status.mock.calls.length).toBe(calls)
  })

  it('shows an error message when the status cannot be loaded', async () => {
    mocks.status.mockRejectedValue(new Error('offline'))

    const wrapper = await mountView(HomeView)

    expect(wrapper.get('[role="alert"]').text()).not.toBe('')
  })
})

describe('GroupsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('lists groups with the reasons in plain language and hides unknown reason codes', async () => {
    mocks.status.mockResolvedValue(inGroup)
    mocks.mine.mockResolvedValue([group])

    const wrapper = await mountView(GroupsView)

    const card = wrapper.get('[data-testid="group-g1"]')
    expect(card.text()).toContain('Zeichnen & Musik')
    expect(card.text()).toContain('4 Mitglieder · Kreativität')
    expect(card.text()).toContain('Ihr interessiert euch für Zeichnen und Musik.')
    expect(card.text()).toContain('Ihr habt ähnliche Ziele: Gemeinsame Projekte.')
    expect(card.findAll('li')).toHaveLength(2)
    expect(card.text()).toContain('Admin')
  })

  it('shows the waiting card instead of an empty page while the user waits', async () => {
    mocks.status.mockResolvedValue(waiting())
    mocks.mine.mockResolvedValue([])

    const wrapper = await mountView(GroupsView)

    expect(wrapper.find('[data-testid="matching-status"]').exists()).toBe(true)
  })

  it('points users without a group and without onboarding to the interests', async () => {
    mocks.status.mockResolvedValue({
      state: 'NeedsOnboarding',
      waitingSince: null,
      lastCheckedAt: null,
      groupCount: 0,
    })
    mocks.mine.mockResolvedValue([])

    const wrapper = await mountView(GroupsView)

    expect(wrapper.get('[data-testid="no-groups"]').text()).toContain('Interessen auswählen')
  })

  it('shows an error when the groups cannot be loaded', async () => {
    mocks.status.mockResolvedValue(inGroup)
    mocks.mine.mockRejectedValue(new Error('offline'))

    const wrapper = await mountView(GroupsView)

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })
})
