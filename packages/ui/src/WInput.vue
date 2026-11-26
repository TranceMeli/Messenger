<script setup lang="ts">
import { computed, useId } from 'vue'

const props = withDefaults(
  defineProps<{
    label: string
    type?: string
    error?: string | null
    hint?: string
    autocomplete?: string
    placeholder?: string
    required?: boolean
    maxlength?: number
    disabled?: boolean
  }>(),
  { type: 'text', error: null, hint: '', required: false },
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
    <input
      :id="id"
      v-model="model"
      :type="type"
      :autocomplete="autocomplete"
      :placeholder="placeholder"
      :required="required"
      :maxlength="maxlength"
      :disabled="disabled"
      :aria-invalid="error ? 'true' : undefined"
      :aria-describedby="describedBy"
      class="min-h-11 rounded-md border bg-surface px-3 text-base text-fg placeholder:text-fg-3 focus-visible:border-focus disabled:opacity-60"
      :class="error ? 'border-danger' : 'border-line'"
    />
    <p v-if="error" :id="`${id}-error`" class="text-sm text-danger-fg">{{ error }}</p>
    <p v-else-if="hint" :id="`${id}-hint`" class="text-sm text-fg-2">{{ hint }}</p>
  </div>
</template>
