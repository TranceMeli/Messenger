import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { GroupSummary, MatchingProfile } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  getMine: vi.fn(),
  setInterests: vi.fn(),
  setGoals: vi.fn(),
  updatePreferences: vi.fn(),
  completeOnboarding: vi.fn(),
  interests: vi.fn(),
  goals: vi.fn(),
  status: vi.fn(),
  mine: vi.fn(),
  mute: vi.fn(),
  leave: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    matching: {
      getMine: mocks.getMine,
      setInterests: mocks.setInterests,
      setGoals: mocks.setGoals,
      updatePreferences: mocks.updatePreferences,
      completeOnboarding: mocks.completeOnboarding,
      status: mocks.status,
    },
    catalog: { interests: mocks.interests, goals: mocks.goals },
    groups: { mine: mocks.mine, mute: mocks.mute, leave: mocks.leave },
  },
  apiClient: { refresh: vi.fn() },
}))

import { useMatchingStore } from './matching'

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

describe('matching store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('loads the profile once unless forced', async () => {
    mocks.getMine.mockResolvedValue(profile())
    const store = useMatchingStore()

    await store.loadProfile()
    await store.loadProfile()
    await store.loadProfile(true)

    expect(mocks.getMine).toHaveBeenCalledTimes(2)
    expect(store.isLoaded).toBe(true)
  })

  it('treats a missing profile as onboarding not completed', () => {
    expect(useMatchingStore().onboardingCompleted).toBe(false)
  })

  it('stores the server answer after saving interests, goals and preferences', async () => {
    const store = useMatchingStore()
    mocks.setInterests.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
    mocks.setGoals.mockResolvedValue(profile({ interestIds: [1, 2, 3], goalIds: [5] }))

    await store.saveInterests([1, 2, 3])
    expect(store.profile?.interestIds).toEqual([1, 2, 3])
    await store.saveGoals([5])
    expect(store.profile?.goalIds).toEqual([5])
    expect(mocks.setInterests).toHaveBeenCalledWith([1, 2, 3])
  })

  it('marks onboarding as completed from the server answer', async () => {
    const store = useMatchingStore()
    mocks.completeOnboarding.mockResolvedValue(profile({ onboardingCompleted: true }))

    await store.completeOnboarding()

    expect(store.onboardingCompleted).toBe(true)
  })

  it('does not change state when saving fails', async () => {
    const store = useMatchingStore()
    mocks.getMine.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
    await store.loadProfile()
    mocks.setInterests.mockRejectedValue(new Error('400'))

    await expect(store.saveInterests([9])).rejects.toThrow()

    expect(store.profile?.interestIds).toEqual([1, 2, 3])
  })

  it('loads the catalogs only once', async () => {
    mocks.interests.mockResolvedValue([{ id: 1, key: 'k', name: 'Kreativ', interests: [] }])
    mocks.goals.mockResolvedValue([{ id: 1, key: 'g', name: 'Ziel', description: '' }])
    const store = useMatchingStore()

    await store.loadCatalog()
    await store.loadCatalog()

    expect(mocks.interests).toHaveBeenCalledTimes(1)
    expect(store.interestCatalog).toHaveLength(1)
  })

  it('loads status and groups', async () => {
    mocks.status.mockResolvedValue({
      state: 'InGroup',
      waitingSince: null,
      lastCheckedAt: null,
      groupCount: 1,
    })
    mocks.mine.mockResolvedValue([{ id: 'g', name: 'Gruppe' }])
    const store = useMatchingStore()

    await store.loadStatus()
    await store.loadGroups()

    expect(store.status?.state).toBe('InGroup')
    expect(store.groups).toHaveLength(1)
  })

  it('drops the old status after completing onboarding', async () => {
    mocks.status.mockResolvedValue({
      state: 'NeedsOnboarding',
      waitingSince: null,
      lastCheckedAt: null,
      groupCount: 0,
    })
    mocks.completeOnboarding.mockResolvedValue(profile({ onboardingCompleted: true }))
    const store = useMatchingStore()
    await store.loadStatus()

    await store.completeOnboarding()

    expect(store.status).toBeNull()
  })

  it('also forgets status and groups on reset', async () => {
    mocks.status.mockResolvedValue({
      state: 'InGroup',
      waitingSince: null,
      lastCheckedAt: null,
      groupCount: 1,
    })
    mocks.mine.mockResolvedValue([{ id: 'g', name: 'Gruppe' }])
    const store = useMatchingStore()
    await store.loadStatus()
    await store.loadGroups()

    store.reset()

    expect(store.status).toBeNull()
    expect(store.groups).toEqual([])
  })

  it('forgets the profile on reset but keeps the public catalogs', async () => {
    mocks.getMine.mockResolvedValue(profile({ interestIds: [1, 2, 3] }))
    mocks.interests.mockResolvedValue([{ id: 1, key: 'k', name: 'Kreativ', interests: [] }])
    mocks.goals.mockResolvedValue([{ id: 1, key: 'g', name: 'Ziel', description: '' }])
    const store = useMatchingStore()
    await store.loadProfile()
    await store.loadCatalog()

    store.reset()

    expect(store.profile).toBeNull()
    expect(store.interestCatalog).toHaveLength(1)
  })

  describe('groups', () => {
    const group = { id: 'g1', name: 'A', isMuted: false } as GroupSummary

    it('mutes at once and keeps the state when the server accepts', async () => {
      const store = useMatchingStore()
      store.groups = [{ ...group }]
      mocks.mute.mockResolvedValue(undefined)

      await store.setMuted('g1', true)

      expect(mocks.mute).toHaveBeenCalledWith('g1', true)
      expect(store.groups[0]!.isMuted).toBe(true)
    })

    it('rolls the mute switch back when the server refuses', async () => {
      const store = useMatchingStore()
      store.groups = [{ ...group }]
      mocks.mute.mockRejectedValue(new Error('offline'))

      await expect(store.setMuted('g1', true)).rejects.toThrow('offline')

      expect(store.groups[0]!.isMuted).toBe(false)
    })

    it('reloads groups and status after leaving', async () => {
      const store = useMatchingStore()
      store.groups = [{ ...group }]
      mocks.leave.mockResolvedValue(undefined)
      mocks.mine.mockResolvedValue([])
      mocks.status.mockResolvedValue({ state: 'Waiting' })

      await store.leaveGroup('g1')

      expect(mocks.leave).toHaveBeenCalledWith('g1')
      expect(store.groups).toEqual([])
      expect(store.status?.state).toBe('Waiting')
    })

    it('does not reload anything when leaving fails', async () => {
      const store = useMatchingStore()
      mocks.leave.mockRejectedValue(new Error('x'))

      await expect(store.leaveGroup('g1')).rejects.toThrow()

      expect(mocks.mine).not.toHaveBeenCalled()
    })
  })
})
