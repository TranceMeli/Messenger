<script setup lang="ts">
withDefaults(defineProps<{ variant?: 'error' | 'info' | 'success' }>(), { variant: 'error' })

const styles = {
  error: 'bg-danger-bg text-danger-fg',
  info: 'bg-info-bg text-info-fg',
  success: 'bg-success-bg text-success-fg',
}
</script>

<template>
  <div
    class="rounded-md px-4 py-3 text-sm"
    :class="styles[variant]"
    :role="variant === 'error' ? 'alert' : 'status'"
  >
    <slot />
  </div>
</template>
