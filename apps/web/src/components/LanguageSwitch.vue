<script setup lang="ts">
import { LOCALES, isLocale, locale } from '@weeoo/i18n'
import { t } from '@/i18n'
import { chooseLanguage } from '@/lib/language'

function onChange(event: Event) {
  const value = (event.target as HTMLSelectElement).value
  if (isLocale(value)) void chooseLanguage(value)
}
</script>

<template>
  <select
    :value="locale"
    :aria-label="t('language.label')"
    class="min-h-11 rounded-md border border-line bg-surface px-2 text-sm font-semibold text-fg hover:bg-surface-2"
    data-testid="language-switch"
    @change="onChange"
  >
    <option v-for="l in LOCALES" :key="l.value" :value="l.value">{{ l.label }}</option>
  </select>
</template>
