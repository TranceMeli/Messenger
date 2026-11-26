<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import type { MatchingPreferences } from '@weeoo/models'
import { WAlert, WButton } from '@weeoo/ui'
import MatchingPreferencesForm from '@/components/matching/MatchingPreferencesForm.vue'
import OnboardingLayout from '@/components/OnboardingLayout.vue'
import { toFormError } from '@/lib/errors'
import { useMatchingStore } from '@/stores/matching'

const matching = useMatchingStore()
const router = useRouter()

const form = ref<MatchingPreferences>({
  mode: 'Combined',
  groupSize: 'Medium',
  openness: 'Medium',
  intensity: 'Normal',
  activityTimes: [],
  allowAssignments: true,
})
const loading = ref(true)
const saving = ref(false)
const error = ref<string | null>(null)

onMounted(async () => {
  try {
    await matching.loadProfile()
    if (matching.profile) {
      const p = matching.profile.preferences
      form.value = { ...p, activityTimes: [...p.activityTimes] }
    }
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})

async function finish(withChanges: boolean) {
  saving.value = true
  error.value = null
  try {
    // „Mit Standardwerten fortfahren“ speichert nichts, schließt das Onboarding aber ab.
    if (withChanges) await matching.savePreferences({ ...form.value })
    await matching.completeOnboarding()
    await router.push({ name: 'home' })
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <OnboardingLayout
    :step="3"
    optional
    back-to="/onboarding/goals"
    title="Wie magst du es?"
    subtitle="Die Vorgaben passen für die meisten. Ändere nur, was dir wichtig ist."
  >
    <p v-if="loading" class="text-fg-2" role="status">Wird geladen …</p>
    <WAlert v-if="error">{{ error }}</WAlert>

    <MatchingPreferencesForm v-if="!loading" v-model="form" />

    <template #actions>
      <WButton block :loading="saving" @click="finish(true)">Fertig: Gruppe suchen</WButton>
      <WButton variant="ghost" block :disabled="saving" @click="finish(false)"
        >Mit Standardwerten fortfahren</WButton
      >
    </template>
  </OnboardingLayout>
</template>
