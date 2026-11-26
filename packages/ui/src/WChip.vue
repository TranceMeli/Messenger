<script setup lang="ts">
defineProps<{ label: string }>()
const selected = defineModel<boolean>({ default: false })
</script>

<template>
  <button
    type="button"
    :aria-pressed="selected"
    class="inline-flex min-h-11 items-center gap-1.5 rounded-full border-2 px-4 text-[15px] transition-colors"
    :class="
      selected
        ? 'border-select-border bg-primary-soft font-semibold text-primary-soft-fg'
        : 'border-line bg-surface font-medium text-fg hover:bg-surface-2'
    "
    @click="selected = !selected"
  >
    <!-- Haken zusätzlich zu Rahmen und Farbe: Auswahl darf nie nur über Farbe erkennbar sein. -->
    <svg
      v-if="selected"
      width="16"
      height="16"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      stroke-width="2.5"
      stroke-linecap="round"
      stroke-linejoin="round"
      aria-hidden="true"
    >
      <path d="M5 12.5l4.5 4.5L19 7.5" />
    </svg>
    {{ label }}
  </button>
</template>
