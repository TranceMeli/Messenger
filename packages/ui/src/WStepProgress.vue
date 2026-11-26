<script setup lang="ts">
defineProps<{ current: number; total: number }>()
</script>

<template>
  <div class="flex gap-1.5" role="img" :aria-label="`Fortschritt: Schritt ${current} von ${total}`">
    <span
      v-for="step in total"
      :key="step"
      class="h-1.5 flex-1 rounded-full"
      :class="step <= current ? 'bg-primary' : 'bg-surface-3'"
    />
  </div>
</template>
