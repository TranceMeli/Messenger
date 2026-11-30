<script setup lang="ts">
import { t } from '@/i18n'
withDefaults(defineProps<{ size?: number }>(), { size: 32 })
</script>

<template>
  <span
    class="inline-flex items-center justify-center gap-[3px] rounded-[10px] bg-honey-500"
    :style="{ width: `${size}px`, height: `${size}px` }"
    role="img"
    :aria-label="t('brand.logo')"
  >
    <span
      class="rounded-full bg-navy-900"
      :style="{ width: `${size / 4}px`, height: `${size / 4}px` }"
    />
    <span
      class="rounded-full bg-navy-900"
      :style="{ width: `${size / 4}px`, height: `${size / 4}px` }"
    />
  </span>
</template>
