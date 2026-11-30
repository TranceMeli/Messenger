import { flushPromises, mount } from '@vue/test-utils'
import { AxiosError } from 'axios'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { GroupDetail, ModerationNotice, ModerationReport } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  reports: vi.fn(),
  decide: vi.fn(),
  notices: vi.fn(),
  acknowledge: vi.fn(),
  detail: vi.fn(),
  blocked: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    moderation: {
      reports: mocks.reports,
      decide: mocks.decide,
      notices: mocks.notices,
      acknowledge: mocks.acknowledge,
    },
    groups: { detail: mocks.detail },
    blocks: { list: mocks.blocked },
  },
  apiClient: { refresh: vi.fn() },
}))

import ModerationNotices from '@/components/ModerationNotices.vue'
import GroupDetailView from './GroupDetailView.vue'
import GroupReportsView from './GroupReportsView.vue'

const report = (overrides: Partial<ModerationReport> = {}): ModerationReport => ({
  id: 'r1',
  reportedUserId: 'p',
  reportedName: 'Pia',
  reportedRole: 'Member',
  reporterName: 'Rita',
  reason: 'Harassment',
  details: 'Beleidigt andere.',
  status: 'Open',
  createdAt: '2026-11-26T10:00:00',
  canAct: true,
  messageText: null,
  messageSentAt: null,
  messageSource: null,
  ...overrides,
})

const problem = (status: number, title = 'x') =>
  new AxiosError('x', 'ERR_BAD_REQUEST', undefined, undefined, { status, data: { title } } as never)

async function mountReports() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/groups/:id', component: { template: '<p />' } },
      { path: '/groups/:id/reports', component: GroupReportsView },
    ],
  })
  await router.push('/groups/g1/reports')
  await router.isReady()
  const wrapper = mount(GroupReportsView, {
    global: { plugins: [pinia, router] },
    attachTo: document.body,
  })
  await flushPromises()
  return wrapper
}

describe('GroupReportsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    document.body.innerHTML = ''
  })

  it('lists open reports with reporter, reason and text, and decided ones separately', async () => {
    mocks.reports.mockResolvedValue([
      report(),
      report({ id: 'r2', reportedName: 'Quirin', status: 'Closed' }),
    ])

    const wrapper = await mountReports()

    const open = wrapper.get('[data-testid="open-reports"]').text()
    expect(open).toContain('Pia')
    expect(open).toContain('Belästigung oder Beleidigung')
    expect(open).toContain('Gemeldet von Rita')
    expect(open).toContain('Beleidigt andere.')
    expect(wrapper.get('[data-testid="decided-reports"]').text()).toContain('Quirin')
    expect(wrapper.get('[data-testid="decided-reports"]').text()).toContain('Entschieden')
  })

  it('says so when nothing is open', async () => {
    mocks.reports.mockResolvedValue([])

    const wrapper = await mountReports()

    expect(wrapper.find('[data-testid="no-open"]').exists()).toBe(true)
  })

  it('shows a plain message instead of data when access is denied', async () => {
    mocks.reports.mockRejectedValue(problem(403))

    const wrapper = await mountReports()

    expect(wrapper.get('[data-testid="denied"]').text()).toContain('nicht verfügbar')
    expect(wrapper.find('[data-testid="open-reports"]').exists()).toBe(false)
  })

  it('offers only dismissing when the moderator cannot act against that person', async () => {
    mocks.reports.mockResolvedValue([report({ canAct: false, reportedRole: 'Admin' })])

    const wrapper = await mountReports()

    expect(wrapper.find('[data-testid="warn"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="remove"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="dismiss"]').exists()).toBe(true)
    expect(wrapper.text()).toContain('nur abweisen')
  })

  it('explains that a person who left cannot be warned or removed', async () => {
    mocks.reports.mockResolvedValue([report({ canAct: false, reportedRole: null })])

    const wrapper = await mountReports()

    expect(wrapper.text()).toContain('nicht mehr in der Gruppe')
    expect(wrapper.find('[data-testid="remove"]').exists()).toBe(false)
  })

  it('asks before removing and states the consequences', async () => {
    mocks.reports.mockResolvedValue([report()])
    const wrapper = await mountReports()

    await wrapper.get('[data-testid="remove"]').trigger('click')

    const dialog = wrapper.get('[role="dialog"]')
    expect(dialog.text()).toContain('Pia aus der Gruppe entfernen?')
    expect(dialog.text()).toContain('nie wieder automatisch zugeordnet')
    expect(mocks.decide).not.toHaveBeenCalled()
  })

  it('does nothing when the dialog is cancelled', async () => {
    mocks.reports.mockResolvedValue([report()])
    const wrapper = await mountReports()
    await wrapper.get('[data-testid="warn"]').trigger('click')

    await wrapper.get('[data-testid="decision-cancel"]').trigger('click')

    expect(mocks.decide).not.toHaveBeenCalled()
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
  })

  it.each([
    ['warn', 'Warn', 'Pia wurde verwarnt.'],
    ['remove', 'Remove', 'Pia wurde aus der Gruppe entfernt.'],
    ['dismiss', 'Dismiss', 'Die Meldung wurde abgewiesen.'],
  ])(
    'sends the %s decision with the note, confirms and reloads',
    async (testId, action, message) => {
      mocks.reports
        .mockResolvedValueOnce([report()])
        .mockResolvedValue([report({ status: 'Closed' })])
      mocks.decide.mockResolvedValue(undefined)
      const wrapper = await mountReports()

      await wrapper.get(`[data-testid="${testId}"]`).trigger('click')
      await wrapper.get('[role="dialog"] textarea').setValue('  Erster Fall  ')
      await wrapper.get('[data-testid="decision-confirm"]').trigger('click')
      await flushPromises()

      expect(mocks.decide).toHaveBeenCalledWith('g1', 'r1', action, 'Erster Fall')
      expect(wrapper.text()).toContain(message)
      expect(wrapper.find('[data-testid="open-reports"]').exists()).toBe(false)
      expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
    },
  )

  it('sends no note when the field is empty', async () => {
    mocks.reports.mockResolvedValue([report()])
    mocks.decide.mockResolvedValue(undefined)
    const wrapper = await mountReports()

    await wrapper.get('[data-testid="dismiss"]').trigger('click')
    await wrapper.get('[data-testid="decision-confirm"]').trigger('click')
    await flushPromises()

    expect(mocks.decide).toHaveBeenCalledWith('g1', 'r1', 'Dismiss', null)
  })

  it('keeps the dialog open and shows the message when the server refuses, for example for an already decided report', async () => {
    mocks.reports.mockResolvedValue([report()])
    mocks.decide.mockRejectedValue(problem(409, 'Diese Meldung ist bereits entschieden.'))
    const wrapper = await mountReports()

    await wrapper.get('[data-testid="warn"]').trigger('click')
    await wrapper.get('[data-testid="decision-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[role="dialog"]').text()).toContain(
      'Diese Meldung ist bereits entschieden.',
    )
  })
})

describe('ModerationNotices', () => {
  const notice = (type: ModerationNotice['type'], id = 'n1'): ModerationNotice => ({
    id,
    type,
    groupName: 'Zeichnen & Musik',
    createdAt: '2026-11-26T10:00:00',
  })

  beforeEach(() => vi.clearAllMocks())

  it('shows nothing when there are no notices', async () => {
    mocks.notices.mockResolvedValue([])

    const wrapper = mount(ModerationNotices)
    await flushPromises()

    expect(wrapper.find('[data-testid="moderation-notices"]').exists()).toBe(false)
  })

  it('shows a warning with the group, and no reporter or report text', async () => {
    mocks.notices.mockResolvedValue([notice('Warning')])

    const wrapper = mount(ModerationNotices)
    await flushPromises()

    const text = wrapper.get('[data-testid="notice-Warning"]').text()
    expect(text).toContain('verwarnt')
    expect(text).toContain('Zeichnen & Musik')
    expect(text).not.toMatch(/gemeldet|Meldung/i)
  })

  it('tells a removed person that the group will not be assigned again', async () => {
    mocks.notices.mockResolvedValue([notice('Removal')])

    const wrapper = mount(ModerationNotices)
    await flushPromises()

    expect(wrapper.get('[data-testid="notice-Removal"]').text()).toContain(
      'nicht wieder zugeordnet',
    )
  })

  it('acknowledges a notice and removes it', async () => {
    mocks.notices.mockResolvedValue([notice('Warning'), notice('Removal', 'n2')])
    mocks.acknowledge.mockResolvedValue(undefined)
    const wrapper = mount(ModerationNotices)
    await flushPromises()

    await wrapper.get('[data-testid="notice-Warning"] button').trigger('click')
    await flushPromises()

    expect(mocks.acknowledge).toHaveBeenCalledWith('n1')
    expect(wrapper.find('[data-testid="notice-Warning"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="notice-Removal"]').exists()).toBe(true)
  })

  it('keeps the notice when acknowledging fails', async () => {
    mocks.notices.mockResolvedValue([notice('Warning')])
    mocks.acknowledge.mockRejectedValue(new Error('offline'))
    const wrapper = mount(ModerationNotices)
    await flushPromises()

    await wrapper.get('[data-testid="notice-Warning"] button').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="notice-Warning"]').exists()).toBe(true)
  })

  it('does not break the page when loading fails', async () => {
    mocks.notices.mockRejectedValue(new Error('offline'))

    const wrapper = mount(ModerationNotices)
    await flushPromises()

    expect(wrapper.find('[data-testid="moderation-notices"]').exists()).toBe(false)
  })
})

describe('link to the reports from the group detail', () => {
  const detail = (permissions: string[]): GroupDetail => ({
    id: 'g1',
    name: 'Zeichnen & Musik',
    description: null,
    topic: 'Creativity',
    memberCount: 1,
    seeksMembers: false,
    createdAt: '2026-11-25T10:00:00',
    interests: [],
    myRole: 'Moderator',
    permissions,
    members: [],
  })

  async function mountDetail(permissions: string[]) {
    mocks.detail.mockResolvedValue(detail(permissions))
    mocks.blocked.mockResolvedValue([])
    const pinia = createPinia()
    setActivePinia(pinia)
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        { path: '/groups', component: { template: '<p />' } },
        { path: '/groups/:id', component: GroupDetailView },
        { path: '/groups/:id/reports', component: { template: '<p />' } },
      ],
    })
    await router.push('/groups/g1')
    await router.isReady()
    const wrapper = mount(GroupDetailView, { global: { plugins: [pinia, router] } })
    await flushPromises()
    return wrapper
  }

  it('shows the link to people who may view reports', async () => {
    const wrapper = await mountDetail(['ViewGroup', 'ViewReports'])

    expect(wrapper.get('[data-testid="reports-link"]').attributes('href')).toBe(
      '/groups/g1/reports',
    )
  })

  it('hides it from plain members', async () => {
    const wrapper = await mountDetail(['ViewGroup'])

    expect(wrapper.find('[data-testid="reports-link"]').exists()).toBe(false)
  })
})
