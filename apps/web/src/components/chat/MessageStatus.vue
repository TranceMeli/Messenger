<script setup lang="ts">
import { computed } from 'vue'
import type { MessageStatus } from '@weeoo/models'
import ChatIcon from './ChatIcon.vue'

const props = defineProps<{
  status: MessageStatus | 'Pending'
}>()

// Status immer mit Symbol und Text, nie nur über Farbe. Die Wörter sind für Screenreader, das Symbol für den Blick.
const view = computed(() => {
  switch (props.status) {
    case 'Pending':
      return { icon: 'clock', text: 'Wird gesendet', tone: 'text-fg-3' } as const
    case 'Sent':
      return { icon: 'check', text: 'Gesendet', tone: 'text-fg-3' } as const
    case 'Delivered':
      return { icon: 'checks', text: 'Zugestellt', tone: 'text-fg-3' } as const
    default:
      return { icon: 'checks', text: 'Gelesen', tone: 'text-info-fg' } as const
  }
})
</script>

<template>
  <span
    class="inline-flex items-center gap-1"
    :class="view.tone"
    data-testid="message-status"
    :data-status="status"
  >
    <ChatIcon :name="view.icon" :size="16" />
    <span :class="status === 'Pending' ? '' : 'sr-only'">{{
      status === 'Pending' ? 'Wird gesendet …' : view.text
    }}</span>
  </span>
</template>
