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

/**
 * Die Präferenzen aus dem Onboarding (Größe, Intensität, Zeiten) und auf der Seite „Matching“ derselbe Baustein.
 * `advanced` blendet zusätzlich die Zuordnungsart, die Offenheit und die Pause ein. Im Onboarding wären das zu viele
 * Entscheidungen auf einmal. Wer seine Zuordnung gezielt steuern will, findet sie auf der Seite „Matching“.
 */
defineProps<{ advanced?: boolean }>()
const model = defineModel<MatchingPreferences>({ required: true })

const modeOptions: SegmentOption<MatchingMode>[] = [
  { value: 'Combined', label: 'Kombiniert' },
  { value: 'InterestsOnly', label: 'Nur Interessen' },
  { value: 'Complementary', label: 'Ergänzend' },
]
const modeHint: Partial<Record<MatchingMode, string>> = {
  Combined: 'Kombiniert: Interessen und Ziele zählen gemeinsam.',
  InterestsOnly: 'Nur Interessen: Gleiche Themen kommen zuerst.',
  Complementary: 'Ergänzend: Unterschiedliche Stärken passen zusammen.',
}
const opennessOptions: SegmentOption<OpennessLevel>[] = [
  { value: 'Low', label: 'Gering' },
  { value: 'Medium', label: 'Mittel' },
  { value: 'High', label: 'Hoch' },
]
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
      <h2 class="mb-2 font-semibold">Zuordnung</h2>
      <WSegmented
        :model-value="model.mode"
        label="Zuordnung"
        :options="modeOptions"
        @update:model-value="patch({ mode: $event })"
      />
      <p class="mt-1.5 text-sm text-fg-2">{{ modeHint[model.mode] }}</p>
    </div>

    <div>
      <h2 class="mb-2 font-semibold">Gruppengröße</h2>
      <WSegmented
        :model-value="model.groupSize"
        label="Gruppengröße"
        :options="sizeOptions"
        @update:model-value="patch({ groupSize: $event })"
      />
    </div>

    <div v-if="advanced">
      <h2 class="mb-2 font-semibold">Offenheit für andere Perspektiven</h2>
      <WSegmented
        :model-value="model.openness"
        label="Offenheit für andere Perspektiven"
        :options="opennessOptions"
        @update:model-value="patch({ openness: $event })"
      />
    </div>

    <div>
      <h2 class="mb-2 font-semibold">Gesprächsintensität</h2>
      <WSegmented
        :model-value="model.intensity"
        label="Gesprächsintensität"
        :options="intensityOptions"
        @update:model-value="patch({ intensity: $event })"
      />
      <p class="mt-1.5 text-sm text-fg-2">{{ intensityHint[model.intensity] }}</p>
    </div>

    <div>
      <h2 class="mb-2 font-semibold">Wann bist du meist online?</h2>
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
        label="Neue Zuordnungen erlauben"
        description="Pausieren, ohne Gruppen zu verlassen"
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
      <span
        >Diese Angaben nutzen wir nur für die Zuordnung. Andere Mitglieder sehen sie nicht.</span
      >
    </div>
  </div>
</template>
