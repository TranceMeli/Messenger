import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import type {
  Goal,
  GroupSummary,
  InterestCategory,
  MatchingPreferences,
  MatchingProfile,
  MatchingStatus,
} from '@weeoo/models'
import { api } from '@/services/api'

/**
 * Matching-Angaben des angemeldeten Nutzers, sein Zuordnungsstatus, seine Gruppen und die Kataloge,
 * aus denen er im Onboarding wählt. Der Store wird beim Abmelden geleert, damit keine Angaben an den
 * nächsten Nutzer im selben Browser gelangen.
 */
export const useMatchingStore = defineStore('matching', () => {
  const profile = ref<MatchingProfile | null>(null)
  const status = ref<MatchingStatus | null>(null)
  const groups = ref<GroupSummary[]>([])
  const interestCatalog = ref<InterestCategory[]>([])
  const goalCatalog = ref<Goal[]>([])

  const isLoaded = computed(() => profile.value !== null)
  const onboardingCompleted = computed(() => profile.value?.onboardingCompleted ?? false)

  async function loadProfile(force = false) {
    if (profile.value && !force) return
    profile.value = await api.matching.getMine()
  }

  async function loadCatalog() {
    if (interestCatalog.value.length === 0 || goalCatalog.value.length === 0) {
      const [interests, goals] = await Promise.all([api.catalog.interests(), api.catalog.goals()])
      interestCatalog.value = interests
      goalCatalog.value = goals
    }
  }

  async function loadStatus() {
    status.value = await api.matching.status()
  }

  async function loadGroups() {
    groups.value = await api.groups.mine()
  }

  async function saveInterests(ids: number[]) {
    profile.value = await api.matching.setInterests(ids)
  }

  async function saveGoals(ids: number[]) {
    profile.value = await api.matching.setGoals(ids)
  }

  async function savePreferences(preferences: MatchingPreferences) {
    profile.value = await api.matching.updatePreferences(preferences)
  }

  async function completeOnboarding() {
    profile.value = await api.matching.completeOnboarding()
    // Der alte Status stimmt nach dem Abschluss nicht mehr.
    status.value = null
  }

  function reset() {
    profile.value = null
    status.value = null
    groups.value = []
  }

  return {
    profile,
    status,
    groups,
    interestCatalog,
    goalCatalog,
    isLoaded,
    onboardingCompleted,
    loadProfile,
    loadCatalog,
    loadStatus,
    loadGroups,
    saveInterests,
    saveGoals,
    savePreferences,
    completeOnboarding,
    reset,
  }
})
