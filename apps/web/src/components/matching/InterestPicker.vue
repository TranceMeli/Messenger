<script setup lang="ts">
import type { InterestCategory } from '@weeoo/models'
import { WChip } from '@weeoo/ui'
import { catalogText } from '@/lib/catalog'

/**
 * Die Interessenauswahl für Onboarding und die Seite „Matching“. Der Baustein hält keine eigene Auswahl,
 * die Ansicht entscheidet, wann gespeichert wird.
 */
defineProps<{ categories: InterestCategory[] }>()
const selected = defineModel<Set<number>>({ required: true })

function toggle(id: number, on: boolean) {
  // Neues Set, damit Vue die Änderung sicher erkennt.
  const next = new Set(selected.value)
  if (on) next.add(id)
  else next.delete(id)
  selected.value = next
}
</script>

<template>
  <div class="flex flex-col gap-5">
    <section v-for="category in categories" :key="category.id">
      <h2 class="mb-2 text-sm font-semibold text-fg-2">{{ catalogText(category.name) }}</h2>
      <div class="flex flex-wrap gap-2">
        <WChip
          v-for="interest in category.interests"
          :key="interest.id"
          :label="catalogText(interest.name)"
          :model-value="selected.has(interest.id)"
          @update:model-value="toggle(interest.id, $event)"
        />
      </div>
    </section>
  </div>
</template>
