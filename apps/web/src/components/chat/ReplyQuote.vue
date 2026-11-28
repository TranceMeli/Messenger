<script setup lang="ts">
import { computed } from 'vue'
import type { ReplyPreview } from '@weeoo/models'

/**
 * Das Zitat in einer Antwort. Ein Tipp springt zur Originalnachricht. Wo es nichts zu zeigen gibt (gelöscht, vor dem
 * Beitritt, blockierte Person), steht ein Hinweis statt des Textes und es gibt keinen Sprung.
 */
const props = defineProps<{ reply: ReplyPreview; meId?: string }>()
const emit = defineEmits<{ jump: [seq: number] }>()

const name = computed(() => (props.reply.senderId === props.meId ? 'Du' : props.reply.senderName))

const note = computed(() => {
  if (props.reply.unavailable) return 'Ursprüngliche Nachricht nicht verfügbar'
  if (props.reply.isDeleted) return 'Nachricht gelöscht'
  if (props.reply.senderBlockedByMe) return 'Nachricht einer blockierten Person'
  return null
})

// Der Name des Knopfs entsteht aus seinem sichtbaren Text (Name, Zitat) und dem versteckten Hinweis, damit er zum Sichtbaren
// passt (WCAG 2.5.3, „Beschriftung im Namen“). Ein eigenes aria-label tat das nicht.
const canJump = computed(() => !props.reply.unavailable && !props.reply.isDeleted)
</script>

<template>
  <component
    :is="canJump ? 'button' : 'div'"
    :type="canJump ? 'button' : undefined"
    class="mb-1.5 block w-full min-w-0 rounded-md border-l-[3px] border-primary bg-black/5 px-2 py-1 text-left"
    :class="canJump ? 'min-h-11 cursor-pointer hover:bg-black/10' : ''"
    data-testid="reply-quote"
    @click="canJump && emit('jump', reply.seq)"
  >
    <span v-if="!reply.unavailable" class="block text-xs font-bold text-fg">{{ name }}</span>
    <span
      v-if="note"
      class="block truncate text-[13px] text-fg-2 italic"
      data-testid="reply-quote-note"
      >{{ note }}</span
    >
    <span v-else class="block truncate text-[13px] text-fg" data-testid="reply-quote-text">{{
      reply.text
    }}</span>
    <span v-if="canJump" class="sr-only">, zur Nachricht springen</span>
  </component>
</template>
