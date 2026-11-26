<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import type {
  ActivityTime,
  ConversationIntensity,
  GroupSizePreference,
  MatchingPreferences,
} from '@weeoo/models'
import { WAlert, WButton, WChip, WSegmented, type SegmentOption } from '@weeoo/ui'
import OnboardingLayout from '@/components/OnboardingLayout.vue'
import { toFormError } from '@/lib/errors'
import { useMatchingStore } from '@/stores/matching'

const matching = useMatchingStore()
const router = useRouter()

const sizeOptions: SegmentOption<GroupSizePreference>[] = [
  { value: 'Small', label: 'Klein', hint: '3–5' },
  { value: 'Medium', label: 'Mittel', hint: '5–10' },
  { value: 'Large', label: 'Groß', hint: '10+' },
]
const intensityOptions: SegmentOption<ConversationIntensity>[] = [
  { value: 'Quiet', label: 'Ruhig' },
  { value: 'Normal', label: 'Normal' },
  { value: 'Lively', label: 'Lebhaft' },
]
const timeOptions: { value: ActivityTime; label: string }[] = [
  { value: 'Morning', label: 'Morgens' },
  { value: 'Afternoon', label: 'Nachmittags' },
  { value: 'Evening', label: 'Abends' },
  { value: 'Weekend', label: 'Wochenende' },
]
const intensityHint: Record<ConversationIntensity, string> = {
  Quiet: 'Ruhig: eher selten Nachrichten, in Ruhe antworten.',
  Normal: 'Normal: ein paar Nachrichten pro Tag.',
  Lively: 'Lebhaft: viel Austausch, oft mehrmals täglich.',
}

const form = reactive<MatchingPreferences>({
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
    if (matching.profile) Object.assign(form, structuredClone(matching.profile.preferences))
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
})

function toggleTime(time: ActivityTime, on: boolean) {
  form.activityTimes = on
    ? [...form.activityTimes, time]
    : form.activityTimes.filter((t) => t !== time)
}

async function finish(withChanges: boolean) {
  saving.value = true
  error.value = null
  try {
    // „Mit Standardwerten fortfahren“ speichert nichts, schließt das Onboarding aber ab.
    if (withChanges) await matching.savePreferences({ ...form })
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

    <div v-if="!loading" class="flex flex-col gap-6">
      <div>
        <h2 class="mb-2 font-semibold">Gruppengröße</h2>
        <WSegmented v-model="form.groupSize" label="Gruppengröße" :options="sizeOptions" />
      </div>

      <div>
        <h2 class="mb-2 font-semibold">Gesprächsintensität</h2>
        <WSegmented
          v-model="form.intensity"
          label="Gesprächsintensität"
          :options="intensityOptions"
        />
        <p class="mt-1.5 text-sm text-fg-2">{{ intensityHint[form.intensity] }}</p>
      </div>

      <div>
        <h2 class="mb-2 font-semibold">Wann bist du meist online?</h2>
        <div class="flex flex-wrap gap-2">
          <WChip
            v-for="time in timeOptions"
            :key="time.value"
            :label="time.label"
            :model-value="form.activityTimes.includes(time.value)"
            @update:model-value="toggleTime(time.value, $event)"
          />
        </div>
      </div>

      <div class="flex gap-2.5 rounded-md bg-info-bg px-3.5 py-3 text-sm text-info-fg">
        <svg
          width="20"
          height="20"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="2"
          stroke-linecap="round"
          stroke-linejoin="round"
          aria-hidden="true"
          class="mt-0.5 shrink-0"
        >
          <rect x="5" y="11" width="14" height="9" rx="2" />
          <path d="M8 11V8a4 4 0 0 1 8 0v3" />
        </svg>
        <span
          >Diese Angaben nutzen wir nur für die Zuordnung. Andere Mitglieder sehen sie nicht.</span
        >
      </div>
    </div>

    <template #actions>
      <WButton block :loading="saving" @click="finish(true)">Fertig: Gruppe suchen</WButton>
      <WButton variant="ghost" block :disabled="saving" @click="finish(false)"
        >Mit Standardwerten fortfahren</WButton
      >
    </template>
  </OnboardingLayout>
</template>
