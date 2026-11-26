<script setup lang="ts">
defineProps<{ title: string; description?: string }>()
const selected = defineModel<boolean>({ default: false })
</script>

<template>
  <button
    type="button"
    role="checkbox"
    :aria-checked="selected"
    class="flex min-h-14 w-full items-center gap-3 rounded-lg border-2 px-3.5 py-2 text-left transition-colors"
    :class="
      selected
        ? 'border-select-border bg-primary-soft'
        : 'border-line bg-surface hover:bg-surface-2'
    "
    @click="selected = !selected"
  >
    <span
      class="flex size-6 shrink-0 items-center justify-center rounded-sm border-2"
      :class="selected ? 'border-fg bg-fg text-fg-inverse' : 'border-fg-2 bg-surface'"
      aria-hidden="true"
    >
      <svg
        v-if="selected"
        width="16"
        height="16"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="3"
        stroke-linecap="round"
        stroke-linejoin="round"
      >
        <path d="M5 12.5l4.5 4.5L19 7.5" />
      </svg>
    </span>
    <span class="min-w-0">
      <span class="block font-semibold text-fg">{{ title }}</span>
      <span
        v-if="description"
        class="block text-sm"
        :class="selected ? 'text-primary-soft-fg' : 'text-fg-2'"
        >{{ description }}</span
      >
    </span>
  </button>
</template>
