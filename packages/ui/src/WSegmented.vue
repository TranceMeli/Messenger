<script setup lang="ts" generic="T extends string">
export interface SegmentOption<V extends string> {
  value: V
  label: string
  /** Zweite, kleinere Zeile, z. B. „5–10“. */
  hint?: string
}

defineProps<{ options: SegmentOption<T>[]; label: string }>()
const model = defineModel<T>({ required: true })
</script>

<template>
  <div role="radiogroup" :aria-label="label" class="flex gap-1 rounded-lg bg-surface-2 p-1">
    <button
      v-for="option in options"
      :key="option.value"
      type="button"
      role="radio"
      :aria-checked="model === option.value"
      class="flex min-h-11 flex-1 flex-col items-center justify-center rounded-md px-2 text-[15px] leading-tight"
      :class="
        model === option.value
          ? 'bg-surface font-semibold text-fg shadow-sm outline-2 -outline-offset-2 outline-fg'
          : 'font-medium text-fg-2 hover:text-fg'
      "
      @click="model = option.value"
    >
      {{ option.label }}
      <span v-if="option.hint" class="text-xs font-normal">{{ option.hint }}</span>
    </button>
  </div>
</template>
