<script setup lang="ts">
import type {
  ActivityTime,
  ConversationIntensity,
  GroupSizePreference,
  MatchingMode,
  MatchingPreferences,
  OpennessLevel,
} from '@weeoo/models'
import { WChip, WSegmented, WToggle, type SegmentOption } from '@weeoo/ui'
import { computed } from 'vue'
import { t } from '@/i18n'

/**
 * Die Präferenzen aus dem Onboarding (Größe, Intensität, Zeiten) und auf der Seite „Matching“ derselbe Baustein.
 * `advanced` blendet zusätzlich die Zuordnungsart, die Offenheit und die Pause ein. Im Onboarding wären das zu viele
 * Entscheidungen auf einmal. Wer seine Zuordnung gezielt steuern will, findet sie auf der Seite „Matching“.
 */
defineProps<{ advanced?: boolean }>()
const model = defineModel<MatchingPreferences>({ required: true })

const modeOptions = computed<SegmentOption<MatchingMode>[]>(() => [
  { value: 'Combined', label: t('prefs.mode.Combined') },
  { value: 'InterestsOnly', label: t('prefs.mode.InterestsOnly') },
  { value: 'Complementary', label: t('prefs.mode.Complementary') },
])
const modeHint = computed<Partial<Record<MatchingMode, string>>>(() => ({
  Combined: t('prefs.modeHint.Combined'),
  InterestsOnly: t('prefs.modeHint.InterestsOnly'),
  Complementary: t('prefs.modeHint.Complementary'),
}))
const opennessOptions = computed<SegmentOption<OpennessLevel>[]>(() => [
  { value: 'Low', label: t('prefs.openness.Low') },
  { value: 'Medium', label: t('prefs.openness.Medium') },
  { value: 'High', label: t('prefs.openness.High') },
])
const sizeOptions = computed<SegmentOption<GroupSizePreference>[]>(() => [
  { value: 'Small', label: t('prefs.size.Small'), hint: '3–5' },
  { value: 'Medium', label: t('prefs.size.Medium'), hint: '5–10' },
  { value: 'Large', label: t('prefs.size.Large'), hint: '10+' },
])
const intensityOptions = computed<SegmentOption<ConversationIntensity>[]>(() => [
  { value: 'Quiet', label: t('prefs.intensity.Quiet') },
  { value: 'Normal', label: t('prefs.intensity.Normal') },
  { value: 'Lively', label: t('prefs.intensity.Lively') },
])
const timeOptions = computed<{ value: ActivityTime; label: string }[]>(() => [
  { value: 'Morning', label: t('prefs.time.Morning') },
  { value: 'Afternoon', label: t('prefs.time.Afternoon') },
  { value: 'Evening', label: t('prefs.time.Evening') },
  { value: 'Weekend', label: t('prefs.time.Weekend') },
])
const intensityHint = computed<Record<ConversationIntensity, string>>(() => ({
  Quiet: t('prefs.intensityHint.Quiet'),
  Normal: t('prefs.intensityHint.Normal'),
  Lively: t('prefs.intensityHint.Lively'),
}))

// Immer ein neues Objekt ausgeben, damit der Elternteil die Änderung sicher erkennt.
function patch(change: Partial<MatchingPreferences>) {
  model.value = { ...model.value, ...change }
}

function toggleTime(time: ActivityTime, on: boolean) {
  patch({
    activityTimes: on
      ? [...model.value.activityTimes, time]
      : model.value.activityTimes.filter((t) => t !== time),
  })
}
</script>

<template>
  <div class="flex flex-col gap-6">
    <div v-if="advanced">
      <h2 class="mb-2 font-semibold">{{ t('prefs.mode') }}</h2>
      <WSegmented
        :model-value="model.mode"
        :label="t('prefs.mode')"
        :options="modeOptions"
        @update:model-value="patch({ mode: $event })"
      />
      <p class="mt-1.5 text-sm text-fg-2">{{ modeHint[model.mode] }}</p>
    </div>

    <div>
      <h2 class="mb-2 font-semibold">{{ t('prefs.size') }}</h2>
      <WSegmented
        :model-value="model.groupSize"
        :label="t('prefs.size')"
        :options="sizeOptions"
        @update:model-value="patch({ groupSize: $event })"
      />
    </div>

    <div v-if="advanced">
      <h2 class="mb-2 font-semibold">{{ t('prefs.openness') }}</h2>
      <WSegmented
        :model-value="model.openness"
        :label="t('prefs.openness')"
        :options="opennessOptions"
        @update:model-value="patch({ openness: $event })"
      />
    </div>

    <div>
      <h2 class="mb-2 font-semibold">{{ t('prefs.intensity') }}</h2>
      <WSegmented
        :model-value="model.intensity"
        :label="t('prefs.intensity')"
        :options="intensityOptions"
        @update:model-value="patch({ intensity: $event })"
      />
      <p class="mt-1.5 text-sm text-fg-2">{{ intensityHint[model.intensity] }}</p>
    </div>

    <div>
      <h2 class="mb-2 font-semibold">{{ t('prefs.times') }}</h2>
      <div class="flex flex-wrap gap-2">
        <WChip
          v-for="time in timeOptions"
          :key="time.value"
          :label="time.label"
          :model-value="model.activityTimes.includes(time.value)"
          @update:model-value="toggleTime(time.value, $event)"
        />
      </div>
    </div>

    <div v-if="advanced" class="border-t border-divider pt-4">
      <WToggle
        :model-value="model.allowAssignments"
        :label="t('prefs.allow')"
        :description="t('prefs.allowDesc')"
        @update:model-value="patch({ allowAssignments: $event })"
      />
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
      <span>{{ t('prefs.privacy') }}</span>
    </div>
  </div>
</template>
