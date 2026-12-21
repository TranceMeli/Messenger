import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory } from 'vue-router'
import type { MatchingProfile } from '@weeoo/models'

const mocks = vi.hoisted(() => ({ refresh: vi.fn(), getMine: vi.fn() }))

vi.mock('@/services/api', () => ({
  api: { matching: { getMine: mocks.getMine } },
  apiClient: { refresh: mocks.refresh },
}))

import { useAuthStore } from '@/stores/auth'
import { createAppRouter } from './index'

const session = {
  accessToken: 't',
  expiresIn: 900,
  user: { id: '1', email: 'a@b.de', displayName: 'Mel' },
  deviceId: 'd',
}

const profile = (onboardingCompleted: boolean): MatchingProfile => ({
  interestIds: onboardingCompleted ? [1, 2, 3] : [],
  goalIds: [],
  preferences: {
    mode: 'Combined',
    groupSize: 'Medium',
    openness: 'Medium',
    intensity: 'Normal',
    activityTimes: [],
    allowAssignments: true,
  },
  onboardingCompleted,
})

describe('route guards', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    mocks.getMine.mockResolvedValue(profile(true))
  })

  it('sends anonymous users from protected pages to the login with a redirect', async () => {
    mocks.refresh.mockResolvedValue(null)
    const router = createAppRouter(createMemoryHistory())

    await router.push('/profile')

    expect(router.currentRoute.value.name).toBe('login')
    expect(router.currentRoute.value.query.redirect).toBe('/profile')
    expect(mocks.getMine).not.toHaveBeenCalled()
  })

  it('restores the session via refresh before deciding', async () => {
    mocks.refresh.mockResolvedValue(session)
    const router = createAppRouter(createMemoryHistory())

    await router.push('/devices')

    expect(router.currentRoute.value.name).toBe('devices')
    expect(useAuthStore().isAuthenticated).toBe(true)
  })

  it('keeps signed-in users away from login and register', async () => {
    mocks.refresh.mockResolvedValue(session)
    const router = createAppRouter(createMemoryHistory())

    await router.push('/login')
    expect(router.currentRoute.value.name).toBe('home')

    await router.push('/register')
    expect(router.currentRoute.value.name).toBe('home')
  })

  it('redirects unknown paths to home (and from there to login when anonymous)', async () => {
    mocks.refresh.mockResolvedValue(null)
    const router = createAppRouter(createMemoryHistory())

    await router.push('/gibt-es-nicht')

    expect(router.currentRoute.value.name).toBe('login')
  })
})

describe('onboarding guard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    mocks.refresh.mockResolvedValue(session)
  })

  it.each(['/', '/profile', '/devices'])(
    'leads users without finished onboarding from %s to the interests step',
    async (path) => {
      mocks.getMine.mockResolvedValue(profile(false))
      const router = createAppRouter(createMemoryHistory())

      await router.push(path)

      expect(router.currentRoute.value.name).toBe('onboarding-interests')
    },
  )

  it('lets users with unfinished onboarding open every onboarding step', async () => {
    mocks.getMine.mockResolvedValue(profile(false))
    const router = createAppRouter(createMemoryHistory())

    await router.push('/onboarding/preferences')

    expect(router.currentRoute.value.name).toBe('onboarding-preferences')
  })

  it('lets users with finished onboarding reach the app', async () => {
    mocks.getMine.mockResolvedValue(profile(true))
    const router = createAppRouter(createMemoryHistory())

    await router.push('/profile')

    expect(router.currentRoute.value.name).toBe('profile')
  })

  it('keeps the onboarding steps reachable after completion, to change interests later', async () => {
    mocks.getMine.mockResolvedValue(profile(true))
    const router = createAppRouter(createMemoryHistory())

    await router.push('/onboarding/interests')

    expect(router.currentRoute.value.name).toBe('onboarding-interests')
  })

  it('loads the matching profile only once per session', async () => {
    mocks.getMine.mockResolvedValue(profile(true))
    const router = createAppRouter(createMemoryHistory())

    await router.push('/profile')
    await router.push('/devices')

    expect(mocks.getMine).toHaveBeenCalledTimes(1)
  })

  it('does not lock users out when the status cannot be loaded', async () => {
    mocks.getMine.mockRejectedValue(new Error('offline'))
    const router = createAppRouter(createMemoryHistory())

    await router.push('/profile')

    expect(router.currentRoute.value.name).toBe('profile')
  })
})

describe('app moderation route', () => {
  const moderator = { ...session, user: { ...session.user, isAppModerator: true } }

  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    mocks.getMine.mockResolvedValue(profile(true))
  })

  it('keeps everyone but the moderation team away from the page', async () => {
    mocks.refresh.mockResolvedValue(session)
    const router = createAppRouter(createMemoryHistory())

    await router.push('/moderation')

    expect(router.currentRoute.value.name).toBe('home')
  })

  it('lets the team in', async () => {
    mocks.refresh.mockResolvedValue(moderator)
    const router = createAppRouter(createMemoryHistory())

    await router.push('/moderation')

    expect(router.currentRoute.value.name).toBe('app-moderation')
  })

  it('sends the team to its page instead of the onboarding, and everyone else to the onboarding', async () => {
    mocks.getMine.mockResolvedValue(profile(false))

    mocks.refresh.mockResolvedValue(moderator)
    const team = createAppRouter(createMemoryHistory())
    await team.push('/')
    expect(team.currentRoute.value.name).toBe('app-moderation')

    setActivePinia(createPinia())
    mocks.refresh.mockResolvedValue(session)
    const others = createAppRouter(createMemoryHistory())
    await others.push('/')
    expect(others.currentRoute.value.name).toBe('onboarding-interests')
  })

  it('keeps the mailbox and the mail links open without login', async () => {
    mocks.refresh.mockResolvedValue(null)
    const router = createAppRouter(createMemoryHistory())

    for (const [path, name] of [
      ['/dev/mailbox', 'dev-mailbox'],
      ['/confirm-email?userId=u&token=t', 'confirm-email'],
      ['/reset-password?userId=u&token=t', 'reset-password'],
      ['/check-mail?email=a@b.de', 'check-mail'],
      ['/forgot-password', 'forgot-password'],
    ] as const) {
      await router.push(path)
      expect(router.currentRoute.value.name).toBe(name)
    }
  })
})
