import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import type {
  Goal,
  GroupSummary,
  InterestCategory,
  MatchingPreferences,
  MatchingProfile,
  MatchingStatus,
  SuggestedInterest,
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
  /** Eigene Vorschläge, die noch geprüft werden. */
  const mySuggestions = ref<SuggestedInterest[]>([])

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

  /** Lädt den Katalog neu, z. B. wenn ein Vorschlag gerade freigegeben wurde und jetzt für alle erscheint. */
  async function reloadInterests() {
    interestCatalog.value = await api.catalog.interests()
  }

  async function loadSuggestions() {
    mySuggestions.value = await api.catalog.mySuggestions()
  }

  /** Schlägt ein Interesse vor und hält Katalog und eigene Vorschläge passend zum Ergebnis aktuell. */
  async function suggestInterest(categoryId: number, name: string) {
    const result = await api.catalog.suggestInterest(categoryId, name)
    if (result.outcome === 'Approved') await reloadInterests()
    await loadSuggestions()
    return result
  }

  async function loadStatus() {
    status.value = await api.matching.status()
  }

  async function loadGroups() {
    groups.value = await api.groups.mine()
  }

  /**
   * Schaltet sofort um und stellt den alten Zustand wieder her, wenn der Server ablehnt.
   * So fühlt sich der Knopf schnell an, ohne dass die Anzeige lügt.
   */
  async function setMuted(groupId: string, muted: boolean) {
    const group = groups.value.find((g) => g.id === groupId)
    if (!group) return
    const before = group.isMuted
    group.isMuted = muted
    try {
      await api.groups.mute(groupId, muted)
    } catch (e) {
      group.isMuted = before
      throw e
    }
  }

  /** Nach dem Austritt stimmen Gruppen und Status nicht mehr: Wer keine Gruppe mehr hat, wartet wieder. */
  async function leaveGroup(groupId: string) {
    await api.groups.leave(groupId)
    await Promise.all([loadGroups(), loadStatus()])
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
    mySuggestions.value = []
  }

  return {
    profile,
    status,
    groups,
    interestCatalog,
    goalCatalog,
    mySuggestions,
    isLoaded,
    onboardingCompleted,
    loadProfile,
    loadCatalog,
    reloadInterests,
    loadSuggestions,
    suggestInterest,
    loadStatus,
    loadGroups,
    setMuted,
    leaveGroup,
    saveInterests,
    saveGoals,
    savePreferences,
    completeOnboarding,
    reset,
  }
})
