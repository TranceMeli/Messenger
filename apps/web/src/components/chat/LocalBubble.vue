<script setup lang="ts">
import { WButton } from '@weeoo/ui'
import { formatClock, type LocalMessage } from '@/lib/chatFormat'
import ChatIcon from './ChatIcon.vue'
import MessageStatus from './MessageStatus.vue'

defineProps<{ message: LocalMessage }>()
const emit = defineEmits<{ retry: []; discard: [] }>()
</script>

<template>
  <div class="flex flex-col items-end" :data-testid="`local-${message.state}`">
    <div
      class="max-w-[80%] rounded-[16px_16px_4px_16px] bg-primary-soft px-3 py-2 text-primary-soft-fg"
      :class="message.state === 'failed' ? 'border-2 border-danger' : ''"
    >
      <p class="text-[15px] leading-snug break-words whitespace-pre-wrap">{{ message.body }}</p>
      <div class="mt-0.5 flex items-center justify-end gap-1.5 text-[11px]">
        <time>{{ formatClock(message.createdAt) }}</time>
        <MessageStatus v-if="message.state === 'pending'" status="Pending" />
        <span v-else class="inline-flex items-center gap-1 font-semibold text-danger-fg">
          <ChatIcon name="alert" :size="14" label="Nicht gesendet" />
          Nicht gesendet
        </span>
      </div>
    </div>
    <!-- Fehler erklären und eine nächste Aktion anbieten. -->
    <div
      v-if="message.state === 'failed'"
      class="mt-1 flex flex-wrap items-center justify-end gap-2"
      role="alert"
    >
      <span class="text-xs text-fg-2">{{ message.error }}</span>
      <WButton variant="secondary" data-testid="retry" @click="emit('retry')"
        >Erneut senden</WButton
      >
      <WButton variant="ghost" data-testid="discard" @click="emit('discard')">Verwerfen</WButton>
    </div>
  </div>
</template>
