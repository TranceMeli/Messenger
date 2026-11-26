<script setup lang="ts">
defineProps<{ label: string; description?: string }>()
const model = defineModel<boolean>({ default: false })
</script>

<template>
  <button
    type="button"
    role="switch"
    :aria-checked="model"
    class="flex min-h-11 w-full items-center gap-3 rounded-md py-2 text-left"
    @click="model = !model"
  >
    <span class="flex-1">
      <span class="block text-sm font-medium text-fg">{{ label }}</span>
      <span v-if="description" class="block text-xs text-fg-2">{{ description }}</span>
    </span>
    <span
      class="relative h-7 w-12 shrink-0 rounded-full border transition-colors"
      :class="model ? 'border-transparent bg-primary' : 'border-fg-3 bg-surface-3'"
      aria-hidden="true"
    >
      <span
        class="absolute top-0.5 size-6 rounded-full transition-all"
        :class="model ? 'right-0.5 bg-navy-900' : 'left-0.5 bg-fg-3'"
      />
    </span>
  </button>
</template>
