<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import type { MatchingPreferences } from '@weeoo/models'
import { MIN_INTERESTS } from '@weeoo/validation'
import { WAlert, WButton, WCard, WOption } from '@weeoo/ui'
import InterestPicker from '@/components/matching/InterestPicker.vue'
import InterestSuggest from '@/components/matching/InterestSuggest.vue'
import MatchingPreferencesForm from '@/components/matching/MatchingPreferencesForm.vue'
import { t } from '@/i18n'
import { catalogText } from '@/lib/catalog'
import { toFormError } from '@/lib/errors'
import { useMatchingStore } from '@/stores/matching'

/**
 * Matching-Angaben nach dem Onboarding ändern. Jeder Abschnitt speichert für sich: Ein Fehler in einem
 * Abschnitt verwirft keine Änderungen in einem anderen. Gruppen, in denen man schon ist, bleiben unberührt,
 * Änderungen wirken sich nur auf künftige Zuordnungen aus.
 */
const matching = useMatchingStore()

type Section = 'interests' | 'goals' | 'preferences'

const interests = ref(new Set<number>())
const goals = ref(new Set<number>())
const preferences = ref<MatchingPreferences | null>(null)

const loading = ref(true)
const loadError = ref<string | null>(null)
const saving = ref<Section | null>(null)
const saved = ref<Section | null>(null)
const errors = ref<Partial<Record<Section, string>>>({})

const missing = computed(() => Math.max(0, MIN_INTERESTS - interests.value.size))

onMounted(async () => {
  try {
    await Promise.all([matching.loadCatalog(), matching.loadProfile(true)])
    const profile = matching.profile!
    interests.value = new Set(profile.interestIds)
    goals.value = new Set(profile.goalIds)
    preferences.value = {
      ...profile.preferences,
      activityTimes: [...profile.preferences.activityTimes],
    }
  } catch (e) {
    loadError.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})

async function save(section: Section, action: () => Promise<void>) {
  saving.value = section
  saved.value = null
  errors.value = { ...errors.value, [section]: undefined }
  try {
    await action()
    saved.value = section
  } catch (e) {
    errors.value = { ...errors.value, [section]: toFormError(e).message }
  } finally {
    saving.value = null
  }
}

const saveInterests = () => save('interests', () => matching.saveInterests([...interests.value]))
const saveGoals = () => save('goals', () => matching.saveGoals([...goals.value]))
const savePreferences = () =>
  save('preferences', () => matching.savePreferences({ ...preferences.value! }))

function toggleGoal(id: number, on: boolean) {
  const next = new Set(goals.value)
  if (on) next.add(id)
  else next.delete(id)
  goals.value = next
}
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('mset.title') }}</h1>
    <p class="mb-6 text-fg-2">
      {{ t('mset.intro') }}
    </p>

    <p v-if="loading" class="text-fg-2" role="status">{{ t('common.loading') }}</p>
    <WAlert v-else-if="loadError">{{ loadError }}</WAlert>

    <div v-else class="flex flex-col gap-6">
      <WCard>
        <section aria-labelledby="interests-title" class="flex flex-col gap-4">
          <div>
            <h2 id="interests-title" class="text-lg font-semibold">{{ t('mset.interests') }}</h2>
            <p class="text-sm text-fg-2">{{ t('mset.pickMin', { min: MIN_INTERESTS }) }}</p>
          </div>
          <InterestPicker v-model="interests" :categories="matching.interestCatalog" />
          <InterestSuggest />
          <WAlert v-if="errors.interests">{{ errors.interests }}</WAlert>
          <WAlert v-if="saved === 'interests'" variant="success" role="status">{{
            t('mset.interestsSaved')
          }}</WAlert>
          <div class="flex flex-wrap items-center gap-3">
            <WButton
              :disabled="missing > 0"
              :loading="saving === 'interests'"
              @click="saveInterests"
              >{{ t('mset.saveInterests') }}</WButton
            >
            <p v-if="missing > 0" class="text-sm text-fg-2" role="status">
              {{ t('mset.missing', { count: missing }) }}
            </p>
          </div>
        </section>
      </WCard>

      <WCard>
        <section aria-labelledby="goals-title" class="flex flex-col gap-4">
          <div>
            <h2 id="goals-title" class="text-lg font-semibold">{{ t('mset.goals') }}</h2>
            <p class="text-sm text-fg-2">
              {{ t('mset.goalsHint') }}
            </p>
          </div>
          <div class="flex flex-col gap-2.5">
            <WOption
              v-for="goal in matching.goalCatalog"
              :key="goal.id"
              :title="catalogText(goal.name)"
              :description="catalogText(goal.description)"
              :model-value="goals.has(goal.id)"
              @update:model-value="toggleGoal(goal.id, $event)"
            />
          </div>
          <WAlert v-if="errors.goals">{{ errors.goals }}</WAlert>
          <WAlert v-if="saved === 'goals'" variant="success" role="status">{{
            t('mset.goalsSaved')
          }}</WAlert>
          <div>
            <WButton :loading="saving === 'goals'" @click="saveGoals">{{
              t('mset.saveGoals')
            }}</WButton>
          </div>
        </section>
      </WCard>

      <WCard v-if="preferences">
        <section aria-labelledby="preferences-title" class="flex flex-col gap-4">
          <h2 id="preferences-title" class="text-lg font-semibold">{{ t('mset.preferences') }}</h2>
          <MatchingPreferencesForm v-model="preferences" advanced />
          <WAlert v-if="errors.preferences">{{ errors.preferences }}</WAlert>
          <WAlert v-if="saved === 'preferences'" variant="success" role="status">{{
            t('mset.preferencesSaved')
          }}</WAlert>
          <div>
            <WButton :loading="saving === 'preferences'" @click="savePreferences">{{
              t('mset.savePreferences')
            }}</WButton>
          </div>
        </section>
      </WCard>
    </div>
  </div>
</template>
