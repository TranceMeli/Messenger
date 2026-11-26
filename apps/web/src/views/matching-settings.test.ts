import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { AxiosError } from 'axios'
import type { MatchingProfile } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  getMine: vi.fn(),
  setInterests: vi.fn(),
  setGoals: vi.fn(),
  updatePreferences: vi.fn(),
  interests: vi.fn(),
  goals: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    matching: {
      getMine: mocks.getMine,
      setInterests: mocks.setInterests,
      setGoals: mocks.setGoals,
      updatePreferences: mocks.updatePreferences,
    },
    catalog: {
      interests: mocks.interests,
      goals: mocks.goals,
      mySuggestions: vi.fn().mockResolvedValue([]),
    },
  },
  apiClient: { refresh: vi.fn() },
}))

import MatchingSettingsView from './MatchingSettingsView.vue'

const profile = (overrides: Partial<MatchingProfile> = {}): MatchingProfile => ({
  interestIds: [1, 2, 3],
  goalIds: [1],
  preferences: {
    mode: 'Combined',
    groupSize: 'Medium',
    openness: 'Medium',
    intensity: 'Normal',
    activityTimes: [],
    allowAssignments: true,
  },
  onboardingCompleted: true,
  ...overrides,
})

const catalog = [
  {
    id: 1,
    key: 'kreativ',
    name: 'Kreativ',
    interests: [
      { id: 1, key: 'zeichnen', name: 'Zeichnen' },
      { id: 2, key: 'musik', name: 'Musik' },
    ],
  },
  {
    id: 2,
    key: 'freizeit',
    name: 'Freizeit',
    interests: [
      { id: 3, key: 'gaming', name: 'Gaming' },
      { id: 4, key: 'sport', name: 'Sport' },
    ],
  },
]
const goals = [
  { id: 1, key: 'a', name: 'Gemeinsame Projekte', description: 'Zusammen bauen' },
  { id: 2, key: 'b', name: 'Lernen', description: 'Voneinander lernen' },
]

async function mountView() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { template: '<p />' } }],
  })
  const wrapper = mount(MatchingSettingsView, { global: { plugins: [pinia, router] } })
  await flushPromises()
  return wrapper
}

const button = (wrapper: ReturnType<typeof mount>, text: string) =>
  wrapper.findAll('button').find((b) => b.text() === text)!
const chip = (wrapper: ReturnType<typeof mount>, name: string) =>
  wrapper.findAll('button[aria-pressed]').find((b) => b.text() === name)!

describe('MatchingSettingsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.interests.mockResolvedValue(catalog)
    mocks.goals.mockResolvedValue(goals)
    mocks.getMine.mockResolvedValue(profile())
  })

  it('shows the saved choices of all three sections', async () => {
    mocks.getMine.mockResolvedValue(
      profile({
        interestIds: [1, 3, 4],
        goalIds: [2],
        preferences: { ...profile().preferences, groupSize: 'Small' },
      }),
    )
    const wrapper = await mountView()

    expect(chip(wrapper, 'Zeichnen').attributes('aria-pressed')).toBe('true')
    expect(chip(wrapper, 'Musik').attributes('aria-pressed')).toBe('false')
    const goalBoxes = wrapper.findAll('[role="checkbox"]')
    expect(goalBoxes.map((b) => b.attributes('aria-checked'))).toEqual(['false', 'true'])
    expect(
      wrapper
        .findAll('[role="radio"][aria-checked="true"]')
        .some((b) => b.text().startsWith('Klein')),
    ).toBe(true)
  })

  it('offers mode, openness and the pause switch, which the onboarding hides', async () => {
    const wrapper = await mountView()

    expect(wrapper.text()).toContain('Kombiniert')
    expect(wrapper.text()).toContain('Offenheit für andere Perspektiven')
    const pause = wrapper.get('[role="switch"]')
    expect(pause.text()).toContain('Neue Zuordnungen erlauben')
    expect(pause.attributes('aria-checked')).toBe('true')
  })

  it('saves the interests alone and confirms it', async () => {
    mocks.setInterests.mockResolvedValue(profile({ interestIds: [1, 2, 3, 4] }))
    const wrapper = await mountView()

    await chip(wrapper, 'Sport').trigger('click')
    await button(wrapper, 'Interessen speichern').trigger('click')
    await flushPromises()

    expect(mocks.setInterests).toHaveBeenCalledWith([1, 2, 3, 4])
    expect(mocks.setGoals).not.toHaveBeenCalled()
    expect(mocks.updatePreferences).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Interessen gespeichert')
  })

  it('blocks saving fewer than three interests and says how many are missing', async () => {
    const wrapper = await mountView()

    await chip(wrapper, 'Gaming').trigger('click')

    expect(button(wrapper, 'Interessen speichern').attributes('disabled')).toBeDefined()
    expect(wrapper.text()).toContain('Noch 1 fehlen')
  })

  it('saves goals, including an empty choice', async () => {
    mocks.setGoals.mockResolvedValue(profile({ goalIds: [] }))
    const wrapper = await mountView()

    await wrapper.findAll('[role="checkbox"]')[0]!.trigger('click')
    await button(wrapper, 'Ziele speichern').trigger('click')
    await flushPromises()

    expect(mocks.setGoals).toHaveBeenCalledWith([])
    expect(wrapper.text()).toContain('Ziele gespeichert')
  })

  it('pauses new assignments without touching other choices', async () => {
    mocks.updatePreferences.mockResolvedValue(profile())
    const wrapper = await mountView()

    await wrapper.get('[role="switch"]').trigger('click')
    await button(wrapper, 'Vorlieben speichern').trigger('click')
    await flushPromises()

    expect(mocks.updatePreferences).toHaveBeenCalledWith(
      expect.objectContaining({ allowAssignments: false, groupSize: 'Medium' }),
    )
    expect(wrapper.text()).toContain('Vorlieben gespeichert')
  })

  it('keeps an error in its own section and leaves the others untouched', async () => {
    mocks.setGoals.mockRejectedValue(
      new AxiosError('x', '400', undefined, undefined, {
        status: 400,
        data: { title: 'Ziele konnten nicht gespeichert werden.' },
        statusText: '',
        headers: {},
        config: {} as never,
      }),
    )
    const wrapper = await mountView()

    await button(wrapper, 'Ziele speichern').trigger('click')
    await flushPromises()

    const alerts = wrapper.findAll('[role="alert"]')
    expect(alerts).toHaveLength(1)
    expect(alerts[0]!.text()).toContain('Ziele konnten nicht gespeichert werden.')
    expect(wrapper.text()).not.toContain('Interessen gespeichert')
  })

  it('shows a load error instead of empty sections', async () => {
    mocks.getMine.mockRejectedValue(new Error('offline'))
    const wrapper = await mountView()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    expect(wrapper.findAll('button[aria-pressed]')).toHaveLength(0)
  })
})
