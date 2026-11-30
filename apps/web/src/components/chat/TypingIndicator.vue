<script setup lang="ts">
import { computed } from 'vue'
import { t } from '@/i18n'
import { WAvatar } from '@weeoo/ui'

const props = defineProps<{ names: string[] }>()

const text = computed(() => {
  const [first, second] = props.names
  if (props.names.length === 1) return t('typing.one', { name: first ?? '' })
  if (props.names.length === 2) return t('typing.two', { first: first ?? '', second: second ?? '' })
  return t('typing.many')
})
</script>

<template>
  <div v-if="names.length > 0" class="flex items-end gap-2" role="status" data-testid="typing">
    <WAvatar :name="names[0] ?? ''" :size="32" />
    <div
      class="flex items-center gap-1 rounded-[16px_16px_16px_4px] bg-surface px-3.5 py-3 shadow-sm"
      aria-hidden="true"
    >
      <span
        v-for="i in 3"
        :key="i"
        class="typing-dot size-1.5 rounded-full bg-fg-2"
        :style="{ animationDelay: `${(i - 1) * 0.2}s` }"
      />
    </div>
    <span class="pb-1.5 text-xs text-fg-2">{{ text }}</span>
  </div>
</template>

<style scoped>
.typing-dot {
  animation: typing-pulse 1.2s infinite;
}

@keyframes typing-pulse {
  0%,
  60%,
  100% {
    opacity: 0.35;
  }
  30% {
    opacity: 1;
  }
}

/* Wer Bewegung reduziert hat, sieht stehende Punkte. */
@media (prefers-reduced-motion: reduce) {
  .typing-dot {
    animation: none;
  }
}
</style>
