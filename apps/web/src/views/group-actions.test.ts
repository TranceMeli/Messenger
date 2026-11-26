import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { GroupSummary } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  status: vi.fn(),
  mine: vi.fn(),
  leave: vi.fn(),
  mute: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    matching: { status: mocks.status },
    groups: { mine: mocks.mine, leave: mocks.leave, mute: mocks.mute },
  },
  apiClient: { refresh: vi.fn() },
}))

import GroupsView from './GroupsView.vue'
import { useAuthStore } from '@/stores/auth'

const base: GroupSummary = {
  id: 'g1',
  name: 'Zeichnen & Musik',
  topic: 'Creativity',
  status: 'Active',
  memberCount: 4,
  role: 'Member',
  isMuted: false,
  seeksMembers: false,
  joinedAt: '2026-11-25T10:05:00',
  interests: [],
  reasons: [],
}

const waitingStatus = {
  state: 'Waiting',
  waitingSince: '2026-11-25T10:00:00',
  lastCheckedAt: null,
  groupCount: 0,
}

async function mountView(group: Partial<GroupSummary> = {}) {
  mocks.mine.mockResolvedValue([{ ...base, ...group }])
  mocks.status.mockResolvedValue({
    state: 'InGroup',
    waitingSince: null,
    lastCheckedAt: null,
    groupCount: 1,
  })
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
      { path: '/', component: GroupsView },
      { path: '/onboarding/interests', component: { template: '<p />' } },
    ],
  })
  await router.push('/')
  await router.isReady()
  const wrapper = mount(GroupsView, {
    global: { plugins: [pinia, router] },
    attachTo: document.body,
  })
  await flushPromises()
  return wrapper
}

describe('group actions', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
  })

  it('mutes, shows a note with text and offers to undo', async () => {
    mocks.mute.mockResolvedValue(undefined)
    const wrapper = await mountView()

    await wrapper.get('[data-testid="mute-button"]').trigger('click')
    await flushPromises()

    expect(mocks.mute).toHaveBeenCalledWith('g1', true)
    expect(wrapper.get('[data-testid="muted-note"]').text()).toContain('Stummgeschaltet')
    expect(wrapper.get('[data-testid="mute-button"]').text()).toBe('Stummschaltung aufheben')
    expect(wrapper.get('[role="status"]').text()).toContain('Rückgängig')
  })

  it('undoes the mute from the toast', async () => {
    mocks.mute.mockResolvedValue(undefined)
    const wrapper = await mountView()
    await wrapper.get('[data-testid="mute-button"]').trigger('click')
    await flushPromises()

    const undo = wrapper.findAll('[role="status"] button').find((b) => b.text() === 'Rückgängig')!
    await undo.trigger('click')
    await flushPromises()

    expect(mocks.mute).toHaveBeenLastCalledWith('g1', false)
    expect(wrapper.find('[data-testid="muted-note"]').exists()).toBe(false)
  })

  it('shows an error and keeps the old state when muting fails', async () => {
    mocks.mute.mockRejectedValue(new Error('offline'))
    const wrapper = await mountView()

    await wrapper.get('[data-testid="mute-button"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="muted-note"]').exists()).toBe(false)
  })

  it('asks before leaving and does nothing when cancelled', async () => {
    const wrapper = await mountView()

    await wrapper.get('[data-testid="leave-button"]').trigger('click')
    expect(wrapper.get('[role="dialog"]').text()).toContain('„Zeichnen & Musik“ verlassen?')
    await wrapper.get('[data-testid="leave-cancel"]').trigger('click')

    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
    expect(mocks.leave).not.toHaveBeenCalled()
  })

  it.each([
    ['Admin', 4, 'Admin-Rolle geht an einen Moderator'],
    ['Moderator', 4, 'Moderator-Rolle ab'],
    ['Member', 1, 'letzte Mitglied'],
  ] as const)('explains the consequence for a %s (%i members)', async (role, memberCount, text) => {
    const wrapper = await mountView({ role, memberCount })

    await wrapper.get('[data-testid="leave-button"]').trigger('click')

    expect(wrapper.get('[role="dialog"]').text()).toContain(text)
  })

  it('does not mention a role for a plain member of a bigger group', async () => {
    const wrapper = await mountView()

    await wrapper.get('[data-testid="leave-button"]').trigger('click')

    expect(wrapper.get('[role="dialog"]').text()).not.toContain('Rolle')
  })

  it('leaves after confirmation and then shows the waiting state', async () => {
    mocks.leave.mockImplementation(async () => {
      mocks.mine.mockResolvedValue([])
      mocks.status.mockResolvedValue(waitingStatus)
    })
    const wrapper = await mountView()

    await wrapper.get('[data-testid="leave-button"]').trigger('click')
    await wrapper.get('[data-testid="leave-confirm"]').trigger('click')
    await flushPromises()

    expect(mocks.leave).toHaveBeenCalledWith('g1')
    expect(wrapper.find('[data-testid="group-g1"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="matching-status"]').text()).toContain('Wird gesucht')
    expect(wrapper.get('[role="status"]').text()).toContain('verlassen')
  })

  it('keeps the group and shows an error when leaving fails', async () => {
    mocks.leave.mockRejectedValue(new Error('offline'))
    const wrapper = await mountView()

    await wrapper.get('[data-testid="leave-button"]').trigger('click')
    await wrapper.get('[data-testid="leave-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="group-g1"]').exists()).toBe(true)
    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })

  it('flags a small group as seeking members and says so in text', async () => {
    const wrapper = await mountView({ seeksMembers: true, memberCount: 2 })

    expect(wrapper.get('[data-testid="seeks-members"]').text()).toContain('Sucht Mitglieder')
  })

  it('shows no such note for a full group', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="seeks-members"]').exists()).toBe(false)
  })
})
