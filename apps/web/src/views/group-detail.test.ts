import { flushPromises, mount } from '@vue/test-utils'
import { AxiosError } from 'axios'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { GroupDetail, GroupMember } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  detail: vi.fn(),
  updateInfo: vi.fn(),
  setRole: vi.fn(),
  report: vi.fn(),
  blocked: vi.fn(),
  block: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    groups: mocks,
    blocks: { list: mocks.blocked, block: mocks.block },
  },
  apiClient: { refresh: vi.fn() },
}))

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

const admin = member({ userId: 'a', displayName: 'Ada', role: 'Admin' })
const mod = member({ userId: 'm', displayName: 'Mo', role: 'Moderator', bio: 'Ich male gern.' })
const plain = member({ userId: 'p', displayName: 'Pia', language: 'de', timeZone: 'Europe/Berlin' })

const detail = (
  role: GroupDetail['myRole'],
  overrides: Partial<GroupDetail> = {},
): GroupDetail => ({
  id: 'g1',
  name: 'Zeichnen & Musik',
  description: 'Wir zeichnen.',
  topic: 'Creativity',
  memberCount: 3,
  seeksMembers: false,
  createdAt: '2026-11-25T10:00:00',
  interests: ['Zeichnen'],
  myRole: role,
  permissions:
    role === 'Admin'
      ? ['ViewGroup', 'EditGroupInfo', 'ManageRoles']
      : role === 'Moderator'
        ? ['ViewGroup']
        : ['ViewGroup'],
  members: [
    { ...admin, isMe: role === 'Admin' },
    { ...mod, isMe: role === 'Moderator' },
    { ...plain, isMe: role === 'Member' },
  ],
  ...overrides,
})

async function mountView() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/groups', component: { template: '<p />' } },
      { path: '/groups/:id', component: GroupDetailView },
    ],
  })
  await router.push('/groups/g1')
  await router.isReady()
  const wrapper = mount(GroupDetailView, { global: { plugins: [pinia, router] } })
  await flushPromises()
  return wrapper
}

describe('GroupDetailView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.blocked.mockResolvedValue([])
  })

  it('shows group, description, interests and members with roles', async () => {
    mocks.detail.mockResolvedValue(detail('Member'))

    const wrapper = await mountView()

    expect(wrapper.get('h1').text()).toBe('Zeichnen & Musik')
    expect(wrapper.text()).toContain('Wir zeichnen.')
    expect(wrapper.text()).toContain('Zeichnen')
    const members = wrapper.get('[data-testid="members"]').text()
    expect(members).toContain('Ada')
    expect(members).toContain('Admin')
    expect(members).toContain('Moderator')
    expect(members).toContain('Pia (Du)')
  })

  it('shows only the profile details the server delivers', async () => {
    mocks.detail.mockResolvedValue(detail('Member'))

    const wrapper = await mountView()

    expect(wrapper.get('[data-testid="member-m"]').text()).toContain('Ich male gern.')
    expect(wrapper.get('[data-testid="member-a"]').text()).not.toContain('Europe')
    expect(wrapper.get('[data-testid="member-p"]').text()).toContain('de · Europe/Berlin')
  })

  it('offers no administration to plain members', async () => {
    mocks.detail.mockResolvedValue(detail('Member'))

    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="edit-info"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="promote"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="demote"]').exists()).toBe(false)
  })

  it('offers no administration to moderators either', async () => {
    mocks.detail.mockResolvedValue(detail('Moderator'))

    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="edit-info"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="promote"]').exists()).toBe(false)
  })

  it('lets the admin promote members and demote moderators, but not touch admins or themselves', async () => {
    mocks.detail.mockResolvedValue(detail('Admin'))

    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="member-a"] button').exists()).toBe(false)
    expect(wrapper.find('[data-testid="member-p"] [data-testid="promote"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="member-m"] [data-testid="demote"]').exists()).toBe(true)
  })

  it('promotes a member and reloads the list', async () => {
    mocks.detail.mockResolvedValueOnce(detail('Admin'))
    mocks.setRole.mockResolvedValue(undefined)
    const wrapper = await mountView()
    mocks.detail.mockResolvedValue(
      detail('Admin', { members: [admin, mod, { ...plain, role: 'Moderator' as const }] }),
    )

    await wrapper.get('[data-testid="member-p"] [data-testid="promote"]').trigger('click')
    await flushPromises()

    expect(mocks.setRole).toHaveBeenCalledWith('g1', 'p', 'Moderator')
    expect(wrapper.text()).toContain('Pia ist jetzt Moderator.')
    expect(wrapper.find('[data-testid="member-p"] [data-testid="demote"]').exists()).toBe(true)
  })

  it('shows an error when changing a role fails', async () => {
    mocks.detail.mockResolvedValue(detail('Admin'))
    mocks.setRole.mockRejectedValue(new Error('offline'))
    const wrapper = await mountView()

    await wrapper.get('[data-testid="member-p"] [data-testid="promote"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })

  it('lets the admin edit name and description', async () => {
    mocks.detail.mockResolvedValue(detail('Admin'))
    mocks.updateInfo.mockResolvedValue(undefined)
    const wrapper = await mountView()

    await wrapper.get('[data-testid="edit-info"]').trigger('click')
    await wrapper.get('input').setValue('Neuer Name')
    await wrapper.get('textarea').setValue('  ')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.updateInfo).toHaveBeenCalledWith('g1', 'Neuer Name', null)
    expect(wrapper.find('form').exists()).toBe(false)
    expect(wrapper.text()).toContain('Gruppeninfo gespeichert.')
  })

  it('shows server validation errors at the field and stays in edit mode', async () => {
    mocks.detail.mockResolvedValue(detail('Admin'))
    const error = new AxiosError('bad', 'ERR_BAD_REQUEST', undefined, undefined, {
      status: 400,
      data: { title: 'Ungültig', errors: { Name: ['Der Name darf nicht leer sein.'] } },
    } as never)
    mocks.updateInfo.mockRejectedValue(error)
    const wrapper = await mountView()

    await wrapper.get('[data-testid="edit-info"]').trigger('click')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('form').exists()).toBe(true)
    expect(wrapper.text()).toContain('Der Name darf nicht leer sein.')
  })

  it('cancels editing without saving', async () => {
    mocks.detail.mockResolvedValue(detail('Admin'))
    const wrapper = await mountView()

    await wrapper.get('[data-testid="edit-info"]').trigger('click')
    const cancel = wrapper.findAll('form button').find((b) => b.text() === 'Abbrechen')!
    await cancel.trigger('click')

    expect(wrapper.find('form').exists()).toBe(false)
    expect(mocks.updateInfo).not.toHaveBeenCalled()
  })

  it('marks a small group as seeking members', async () => {
    mocks.detail.mockResolvedValue(detail('Member', { seeksMembers: true }))

    const wrapper = await mountView()

    expect(wrapper.get('[data-testid="seeks-members"]').text()).toContain('Sucht Mitglieder')
  })

  it('says nothing about the group for a 404', async () => {
    mocks.detail.mockRejectedValue(
      new AxiosError('x', 'ERR_BAD_REQUEST', undefined, undefined, {
        status: 404,
        data: {},
      } as never),
    )

    const wrapper = await mountView()

    expect(wrapper.get('[data-testid="not-found"]').text()).toContain('gibt es für dich nicht')
  })

  it('shows a general error when loading fails otherwise', async () => {
    mocks.detail.mockRejectedValue(new Error('offline'))

    const wrapper = await mountView()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="not-found"]').exists()).toBe(false)
  })
})
