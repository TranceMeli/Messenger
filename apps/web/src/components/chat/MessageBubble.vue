<script setup lang="ts">
import { ref } from 'vue'
import type { ChatMessageDto } from '@weeoo/models'
import { WAvatar } from '@weeoo/ui'
import { formatClock } from '@/lib/chatFormat'
import ChatIcon from './ChatIcon.vue'
import MessageMenu from './MessageMenu.vue'
import MessageStatus from './MessageStatus.vue'

defineProps<{
  message: ChatMessageDto
  showName: boolean
  showAvatar: boolean
  /** Gruppenchat: dort ist „Gelesen von n“ sinnvoll. */
  group: boolean
}>()
const emit = defineEmits<{ receipts: [seq: number]; report: [seq: number] }>()

// Nachrichten blockierter Personen sind eingeklappt. „Anzeigen“ gilt nur für diese Ansicht und nur bis zum Neuladen.
const revealed = ref(false)
</script>

<template>
  <!-- Blockierte Person: Platzhalter statt Text, der Text liegt aber schon vor. -->
  <div
    v-if="message.senderBlockedByMe && !revealed"
    class="flex items-center gap-2"
    data-testid="blocked-message"
  >
    <div class="w-8 shrink-0" />
    <div
      class="flex min-h-11 max-w-[80%] items-center gap-2 rounded-lg border border-dashed border-line px-3 text-sm text-fg-2"
    >
      <ChatIcon name="eyeOff" :size="18" />
      <span>Nachricht einer blockierten Person</span>
      <button
        type="button"
        class="min-h-11 px-1 font-semibold text-fg underline"
        @click="revealed = true"
      >
        Anzeigen
      </button>
    </div>
  </div>

  <div v-else-if="message.isMine" class="flex justify-end" :data-testid="`message-${message.seq}`">
    <div
      class="max-w-[80%] rounded-[16px_16px_4px_16px] bg-primary-soft px-3 py-2 text-primary-soft-fg shadow-sm"
    >
      <p class="text-[15px] leading-snug break-words whitespace-pre-wrap">{{ message.body }}</p>
      <div class="mt-0.5 flex items-center justify-end gap-1.5 text-[11px]">
        <time>{{ formatClock(message.createdAt) }}</time>
        <MessageStatus v-if="message.status" :status="message.status" />
        <button
          v-if="group && (message.readCount ?? 0) > 0"
          type="button"
          class="min-h-6 font-bold underline"
          data-testid="read-by"
          @click="emit('receipts', message.seq)"
        >
          Gelesen von {{ message.readCount }}
        </button>
      </div>
    </div>
  </div>

  <div v-else class="group flex items-end gap-1" :data-testid="`message-${message.seq}`">
    <WAvatar v-if="showAvatar" :name="message.senderName" :size="32" />
    <div v-else class="w-8 shrink-0" />
    <div class="max-w-[80%] rounded-[16px_16px_16px_4px] bg-surface px-3 py-2 shadow-sm">
      <p v-if="showName" class="text-xs font-bold text-fg">{{ message.senderName }}</p>
      <p class="text-[15px] leading-snug break-words whitespace-pre-wrap">{{ message.body }}</p>
      <time class="mt-0.5 block text-right text-[11px] text-fg-2">{{
        formatClock(message.createdAt)
      }}</time>
    </div>
    <!-- Fremde Nachrichten lassen sich kopieren und melden. Eigene nicht melden. -->
    <MessageMenu
      :text="message.body"
      :sender-name="message.senderName"
      @report="emit('report', message.seq)"
    />
  </div>
</template>
