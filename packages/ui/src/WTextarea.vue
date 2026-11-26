<script setup lang="ts">
import { computed, useId } from 'vue'

const props = withDefaults(
  defineProps<{
    label: string
    error?: string | null
    hint?: string
    maxlength?: number
    rows?: number
  }>(),
  { error: null, hint: '', rows: 3 },
)

const model = defineModel<string>({ default: '' })

const id = useId()
const describedBy = computed(() => {
  if (props.error) return `${id}-error`
  if (props.hint) return `${id}-hint`
  return undefined
})
</script>

<template>
  <div class="flex flex-col gap-1.5">
    <label :for="id" class="text-sm font-semibold text-fg">{{ label }}</label>
    <textarea
      :id="id"
      v-model="model"
      :rows="rows"
      :maxlength="maxlength"
      :aria-invalid="error ? 'true' : undefined"
      :aria-describedby="describedBy"
      class="min-h-11 resize-y rounded-md border bg-surface px-3 py-2 text-base text-fg focus-visible:border-focus"
      :class="error ? 'border-danger' : 'border-line'"
    />
    <p v-if="error" :id="`${id}-error`" class="text-sm text-danger-fg">{{ error }}</p>
    <p v-else-if="hint" :id="`${id}-hint`" class="text-sm text-fg-2">{{ hint }}</p>
  </div>
</template>
