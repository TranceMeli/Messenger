<script setup lang="ts">
import { createTranslator } from '@weeoo/i18n'

defineProps<{ current: number; total: number }>()

const t = createTranslator({
  de: { label: 'Fortschritt: Schritt {current} von {total}' },
  en: { label: 'Progress: step {current} of {total}' },
})
</script>

<template>
  <div class="flex gap-1.5" role="img" :aria-label="t('label', { current, total })">
    <span
      v-for="step in total"
      :key="step"
      class="h-1.5 flex-1 rounded-full"
      :class="step <= current ? 'bg-primary' : 'bg-surface-3'"
    />
  </div>
</template>
