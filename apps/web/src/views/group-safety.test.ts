import { flushPromises, mount } from '@vue/test-utils'
import { AxiosError } from 'axios'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { BlockedUser, GroupDetail, GroupMember } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  detail: vi.fn(),
  report: vi.fn(),
  blocked: vi.fn(),
  block: vi.fn(),
  unblock: vi.fn(),
  devices: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    groups: { detail: mocks.detail, report: mocks.report },
    blocks: { list: mocks.blocked, block: mocks.block, unblock: mocks.unblock },
    devices: { list: mocks.devices },
  },
  apiClient: { refresh: vi.fn() },
}))

import DevicesView from './DevicesView.vue'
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

const me = member({ userId: 'me', displayName: 'Ich', isMe: true })
const pia = member({ userId: 'p', displayName: 'Pia' })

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
  permissions: ['ViewGroup', 'ReportMember'],
  members: [me, pia],
}

async function mountComponent(component: object, path = '/groups/g1') {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/groups', component: { template: '<p />' } },
      { path: '/groups/:id', component },
      { path: '/devices', component },
    ],
  })
  await router.push(path)
  await router.isReady()
  const wrapper = mount(component, {
    global: { plugins: [pinia, router] },
    attachTo: document.body,
  })
  await flushPromises()
  return wrapper
}

const problem = (status: number, title: string) =>
  new AxiosError('x', 'ERR_BAD_REQUEST', undefined, undefined, { status, data: { title } } as never)

describe('reporting a member', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
    mocks.detail.mockResolvedValue(detail)
    mocks.blocked.mockResolvedValue([])
  })

  it('offers report and block for others, but not for yourself', async () => {
    const wrapper = await mountComponent(GroupDetailView)

    expect(wrapper.find('[data-testid="member-p"] [data-testid="report"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="member-p"] [data-testid="block"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="member-me"] [data-testid="report"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="member-me"] [data-testid="block"]').exists()).toBe(false)
  })

  it('opens the dialog, explains who sees the report and asks for a reason', async () => {
    const wrapper = await mountComponent(GroupDetailView)

    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')

    const dialog = wrapper.get('[role="dialog"]')
    expect(dialog.text()).toContain('Pia melden')
    expect(dialog.text()).toContain('nur die Moderatoren')
    expect(dialog.text()).toContain('Pia erfährt nicht')
    expect(dialog.findAll('input[type="radio"]')).toHaveLength(5)
  })

  it('does not send without a reason and says what is missing', async () => {
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')

    await wrapper.get('[data-testid="report-send"]').trigger('click')
    await flushPromises()

    expect(mocks.report).not.toHaveBeenCalled()
    expect(wrapper.get('[role="dialog"]').text()).toContain('Bitte wähle einen Grund aus.')
  })

  it('sends reason and optional text, then confirms and marks the person as reported', async () => {
    mocks.report.mockResolvedValue(undefined)
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')

    await wrapper.get('input[value="Harassment"]').setValue(true)
    await wrapper.get('[role="dialog"] textarea').setValue('  Beleidigt andere  ')
    await wrapper.get('[data-testid="report-send"]').trigger('click')
    await flushPromises()

    expect(mocks.report).toHaveBeenCalledWith('g1', 'p', 'Harassment', 'Beleidigt andere')
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
    expect(wrapper.text()).toContain('Deine Meldung zu Pia ist bei den Moderatoren angekommen.')
    expect(wrapper.get('[data-testid="reported-note"]').text()).toBe('Gemeldet')
    expect(wrapper.find('[data-testid="member-p"] [data-testid="report"]').exists()).toBe(false)
  })

  it('sends no text when the field stays empty', async () => {
    mocks.report.mockResolvedValue(undefined)
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')

    await wrapper.get('input[value="Spam"]').setValue(true)
    await wrapper.get('[data-testid="report-send"]').trigger('click')
    await flushPromises()

    expect(mocks.report).toHaveBeenCalledWith('g1', 'p', 'Spam', null)
  })

  it('shows the server message in the dialog and keeps it open, for example for a duplicate report', async () => {
    mocks.report.mockRejectedValue(problem(409, 'Du hast diese Person bereits gemeldet.'))
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')
    await wrapper.get('input[value="Spam"]').setValue(true)

    await wrapper.get('[data-testid="report-send"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[role="dialog"]').text()).toContain(
      'Du hast diese Person bereits gemeldet.',
    )
  })

  it('starts empty again after cancelling', async () => {
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')
    await wrapper.get('input[value="Spam"]').setValue(true)
    await wrapper.get('[data-testid="report-cancel"]').trigger('click')

    await wrapper.get('[data-testid="member-p"] [data-testid="report"]').trigger('click')

    expect((wrapper.get('input[value="Spam"]').element as HTMLInputElement).checked).toBe(false)
  })
})

describe('blocking a member', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
    mocks.detail.mockResolvedValue(detail)
    mocks.blocked.mockResolvedValue([])
  })

  it('asks first and explains the consequences', async () => {
    const wrapper = await mountComponent(GroupDetailView)

    await wrapper.get('[data-testid="member-p"] [data-testid="block"]').trigger('click')

    const dialog = wrapper.get('[role="dialog"]')
    expect(dialog.text()).toContain('Pia blockieren?')
    expect(dialog.text()).toContain('nie derselben Gruppe')
    expect(dialog.text()).toContain('Gemeinsame Gruppen bleiben bestehen')
    expect(mocks.block).not.toHaveBeenCalled()
  })

  it('blocks after confirmation and shows the state as text', async () => {
    mocks.block.mockResolvedValue(undefined)
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="block"]').trigger('click')

    await wrapper.get('[data-testid="block-confirm"]').trigger('click')
    await flushPromises()

    expect(mocks.block).toHaveBeenCalledWith('p')
    expect(wrapper.text()).toContain('Pia ist blockiert.')
    expect(wrapper.get('[data-testid="blocked-note"]').text()).toBe('Blockiert')
    expect(wrapper.find('[data-testid="member-p"] [data-testid="block"]').exists()).toBe(false)
  })

  it('does nothing when cancelled', async () => {
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="block"]').trigger('click')

    await wrapper.get('[data-testid="block-cancel"]').trigger('click')

    expect(mocks.block).not.toHaveBeenCalled()
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
  })

  it('shows people that are already blocked as blocked', async () => {
    mocks.blocked.mockResolvedValue([
      { userId: 'p', displayName: 'Pia', blockedAt: '2026-11-26T10:00:00' },
    ])

    const wrapper = await mountComponent(GroupDetailView)

    expect(wrapper.find('[data-testid="blocked-note"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="member-p"] [data-testid="block"]').exists()).toBe(false)
  })

  it('shows an error and keeps the button when blocking fails', async () => {
    mocks.block.mockRejectedValue(problem(404, 'Diese Person wurde nicht gefunden.'))
    const wrapper = await mountComponent(GroupDetailView)
    await wrapper.get('[data-testid="member-p"] [data-testid="block"]').trigger('click')

    await wrapper.get('[data-testid="block-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="member-p"] [data-testid="block"]').exists()).toBe(true)
  })
})

describe('blocked people on the devices page', () => {
  const entry = (id: string, name: string): BlockedUser => ({
    userId: id,
    displayName: name,
    blockedAt: '2026-11-26T10:00:00',
  })

  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
    mocks.devices.mockResolvedValue([])
  })

  it('says so when nobody is blocked', async () => {
    mocks.blocked.mockResolvedValue([])

    const wrapper = await mountComponent(DevicesView, '/devices')

    expect(wrapper.get('[data-testid="no-blocked"]').text()).toContain('niemanden blockiert')
  })

  it('lists blocked people and lifts a block', async () => {
    mocks.blocked
      .mockResolvedValueOnce([entry('p', 'Pia'), entry('q', 'Quirin')])
      .mockResolvedValue([entry('q', 'Quirin')])
    mocks.unblock.mockResolvedValue(undefined)
    const wrapper = await mountComponent(DevicesView, '/devices')
    expect(wrapper.get('[data-testid="blocked-people"]').text()).toContain('Pia')

    await wrapper.get('[aria-label="Blockade für Pia aufheben"]').trigger('click')
    await flushPromises()

    expect(mocks.unblock).toHaveBeenCalledWith('p')
    expect(wrapper.find('[data-testid="blocked-p"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="blocked-q"]').exists()).toBe(true)
  })

  it('shows an error when lifting fails and keeps the entry', async () => {
    mocks.blocked.mockResolvedValue([entry('p', 'Pia')])
    mocks.unblock.mockRejectedValue(new Error('offline'))
    const wrapper = await mountComponent(DevicesView, '/devices')

    await wrapper.get('[aria-label="Blockade für Pia aufheben"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="blocked-p"]').exists()).toBe(true)
    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })
})
