<script setup lang="ts">
withDefaults(
  defineProps<{ variant?: 'primary' | 'success' | 'warning' | 'danger' | 'info' | 'neutral' }>(),
  { variant: 'neutral' },
)

const styles = {
  primary: 'bg-primary-soft text-primary-soft-fg',
  success: 'bg-success-bg text-success-fg',
  warning: 'bg-warning-bg text-warning-fg',
  danger: 'bg-danger-bg text-danger-fg',
  info: 'bg-info-bg text-info-fg',
  neutral: 'bg-surface-2 text-fg-2',
}
</script>

<template>
  <span
    class="inline-flex h-6 items-center rounded-full px-2.5 text-xs font-semibold"
    :class="styles[variant]"
  >
    <slot />
  </span>
</template>
