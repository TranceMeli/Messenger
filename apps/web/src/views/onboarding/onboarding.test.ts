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
  completeOnboarding: vi.fn(),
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
      completeOnboarding: mocks.completeOnboarding,
    },
    catalog: {
      interests: mocks.interests,
      goals: mocks.goals,
      mySuggestions: vi.fn().mockResolvedValue([]),
    },
  },
  apiClient: { refresh: vi.fn() },
}))

import OnboardingGoalsView from './OnboardingGoalsView.vue'
import OnboardingInterestsView from './OnboardingInterestsView.vue'
import OnboardingPreferencesView from './OnboardingPreferencesView.vue'

const profile = (overrides: Partial<MatchingProfile> = {}): MatchingProfile => ({
  interestIds: [],
  goalIds: [],
  preferences: {
    mode: 'Combined',
    groupSize: 'Medium',
    openness: 'Medium',
    intensity: 'Normal',
    activityTimes: [],
    allowAssignments: true,
  },
  onboardingCompleted: false,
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

async function mountView(component: object, path: string) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', name: 'home', component: { template: '<p>Start</p>' } },
      { path: '/onboarding/interests', name: 'onboarding-interests', component },
      { path: '/onboarding/goals', name: 'onboarding-goals', component },
      { path: '/onboarding/preferences', name: 'onboarding-preferences', component },
    ],
  })
  await router.push(path)
  await router.isReady()
  const wrapper = mount(component, { global: { plugins: [pinia, router] } })
  await flushPromises()
  return { wrapper, router }
}

const chip = (wrapper: ReturnType<typeof mount>, name: string) =>
  wrapper.findAll('button[aria-pressed]').find((b) => b.text() === name)!

describe('OnboardingInterestsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.interests.mockResolvedValue(catalog)
    mocks.goals.mockResolvedValue(goals)
    mocks.getMine.mockResolvedValue(profile())
  })

  it('shows the categories with their interests', async () => {
    const { wrapper } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    expect(wrapper.text()).toContain('Kreativ')
    expect(wrapper.text()).toContain('Freizeit')
    expect(wrapper.findAll('button[aria-pressed]')).toHaveLength(4)
  })

  it('disables Weiter and explains how many are missing until three are chosen', async () => {
    const { wrapper } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    const next = wrapper.findAll('button').find((b) => b.text() === 'Weiter')!
    expect(next.attributes('disabled')).toBeDefined()
    expect(wrapper.get('[role="status"]').text()).toContain('Noch 3 fehlen')

    await chip(wrapper, 'Zeichnen').trigger('click')
    await chip(wrapper, 'Musik').trigger('click')
    expect(wrapper.get('[role="status"]').text()).toContain('2 von mindestens 3')
    expect(next.attributes('disabled')).toBeDefined()
  })

  it('enables Weiter at three interests and marks them as pressed', async () => {
    const { wrapper } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    for (const name of ['Zeichnen', 'Musik', 'Gaming']) await chip(wrapper, name).trigger('click')

    expect(chip(wrapper, 'Zeichnen').attributes('aria-pressed')).toBe('true')
    expect(chip(wrapper, 'Sport').attributes('aria-pressed')).toBe('false')
    const next = wrapper.findAll('button').find((b) => b.text() === 'Weiter')!
    expect(next.attributes('disabled')).toBeUndefined()
    expect(wrapper.get('[role="status"]').text()).toContain('3 gewählt')
  })

  it('removes an interest when it is clicked again', async () => {
    const { wrapper } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    await chip(wrapper, 'Zeichnen').trigger('click')
    await chip(wrapper, 'Zeichnen').trigger('click')

    expect(chip(wrapper, 'Zeichnen').attributes('aria-pressed')).toBe('false')
  })

  it('preselects interests that were saved before', async () => {
    mocks.getMine.mockResolvedValue(profile({ interestIds: [1, 3, 4] }))
    const { wrapper } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    expect(chip(wrapper, 'Zeichnen').attributes('aria-pressed')).toBe('true')
    expect(chip(wrapper, 'Gaming').attributes('aria-pressed')).toBe('true')
    expect(chip(wrapper, 'Musik').attributes('aria-pressed')).toBe('false')
  })

  it('saves the selection and continues with the goals', async () => {
    mocks.setInterests.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
    const { wrapper, router } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    for (const name of ['Zeichnen', 'Musik', 'Gaming']) await chip(wrapper, name).trigger('click')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Weiter')!
      .trigger('click')
    await flushPromises()

    expect(mocks.setInterests).toHaveBeenCalledWith([1, 2, 3])
    expect(router.currentRoute.value.name).toBe('onboarding-goals')
  })

  it('shows the server message and stays on the page when saving fails', async () => {
    mocks.setInterests.mockRejectedValue(
      new AxiosError('x', '400', undefined, undefined, {
        status: 400,
        data: { title: 'Bitte prüfe deine Auswahl.' },
        statusText: '',
        headers: {},
        config: {} as never,
      }),
    )
    const { wrapper, router } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    for (const name of ['Zeichnen', 'Musik', 'Gaming']) await chip(wrapper, name).trigger('click')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Weiter')!
      .trigger('click')
    await flushPromises()

    expect(wrapper.get('[role="alert"]').text()).toContain('Bitte prüfe deine Auswahl.')
    expect(router.currentRoute.value.name).toBe('onboarding-interests')
  })

  it('announces the progress to screen readers', async () => {
    const { wrapper } = await mountView(OnboardingInterestsView, '/onboarding/interests')

    expect(wrapper.find('[aria-label="Fortschritt: Schritt 1 von 3"]').exists()).toBe(true)
  })
})

describe('OnboardingGoalsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.interests.mockResolvedValue(catalog)
    mocks.goals.mockResolvedValue(goals)
    mocks.getMine.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
  })

  it('lists the goals as checkboxes and is marked optional', async () => {
    const { wrapper } = await mountView(OnboardingGoalsView, '/onboarding/goals')

    expect(wrapper.findAll('[role="checkbox"]')).toHaveLength(2)
    expect(wrapper.text()).toContain('optional')
  })

  it('saves chosen goals and continues', async () => {
    mocks.setGoals.mockResolvedValue(profile({ goalIds: [2] }))
    const { wrapper, router } = await mountView(OnboardingGoalsView, '/onboarding/goals')

    await wrapper.findAll('[role="checkbox"]')[1]!.trigger('click')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Weiter')!
      .trigger('click')
    await flushPromises()

    expect(mocks.setGoals).toHaveBeenCalledWith([2])
    expect(router.currentRoute.value.name).toBe('onboarding-preferences')
  })

  it('skips without saving', async () => {
    const { wrapper, router } = await mountView(OnboardingGoalsView, '/onboarding/goals')

    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Überspringen')!
      .trigger('click')
    await flushPromises()

    expect(mocks.setGoals).not.toHaveBeenCalled()
    expect(router.currentRoute.value.name).toBe('onboarding-preferences')
  })
})

describe('OnboardingPreferencesView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.getMine.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
    mocks.updatePreferences.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
    mocks.completeOnboarding.mockResolvedValue(
      profile({ interestIds: [1, 2, 3], onboardingCompleted: true }),
    )
  })

  it('starts with the documented defaults', async () => {
    const { wrapper } = await mountView(OnboardingPreferencesView, '/onboarding/preferences')

    const checked = wrapper.findAll('[role="radio"][aria-checked="true"]').map((b) => b.text())
    expect(checked.some((t) => t.startsWith('Mittel'))).toBe(true)
    expect(checked).toContain('Normal')
  })

  it('saves the choices, completes onboarding and goes home', async () => {
    const { wrapper, router } = await mountView(
      OnboardingPreferencesView,
      '/onboarding/preferences',
    )

    await wrapper
      .findAll('[role="radio"]')
      .find((b) => b.text().startsWith('Klein'))!
      .trigger('click')
    await chip(wrapper, 'Abends').trigger('click')
    await chip(wrapper, 'Wochenende').trigger('click')
    await wrapper
      .findAll('button')
      .find((b) => b.text().startsWith('Fertig'))!
      .trigger('click')
    await flushPromises()

    expect(mocks.updatePreferences).toHaveBeenCalledWith(
      expect.objectContaining({ groupSize: 'Small', activityTimes: ['Evening', 'Weekend'] }),
    )
    expect(mocks.completeOnboarding).toHaveBeenCalledOnce()
    expect(router.currentRoute.value.name).toBe('home')
  })

  it('completes with the defaults without saving preferences', async () => {
    const { wrapper, router } = await mountView(
      OnboardingPreferencesView,
      '/onboarding/preferences',
    )

    await wrapper
      .findAll('button')
      .find((b) => b.text().startsWith('Mit Standardwerten'))!
      .trigger('click')
    await flushPromises()

    expect(mocks.updatePreferences).not.toHaveBeenCalled()
    expect(mocks.completeOnboarding).toHaveBeenCalledOnce()
    expect(router.currentRoute.value.name).toBe('home')
  })

  it('explains the chosen intensity in words', async () => {
    const { wrapper } = await mountView(OnboardingPreferencesView, '/onboarding/preferences')

    await wrapper
      .findAll('[role="radio"]')
      .find((b) => b.text() === 'Lebhaft')!
      .trigger('click')

    expect(wrapper.text()).toContain('oft mehrmals täglich')
  })

  it('tells users that the data stays private', async () => {
    const { wrapper } = await mountView(OnboardingPreferencesView, '/onboarding/preferences')

    expect(wrapper.text()).toContain('Andere Mitglieder sehen sie nicht')
  })
})
