<script setup lang="ts">
import { computed, ref } from 'vue'
import type { ChatMessageDto } from '@weeoo/models'
import { WAvatar } from '@weeoo/ui'
import { t } from '@/i18n'
import { editMinutesLeft, formatClock } from '@/lib/chatFormat'
import AttachmentView from './AttachmentView.vue'
import ChatIcon from './ChatIcon.vue'
import MessageMenu from './MessageMenu.vue'
import MessageStatus from './MessageStatus.vue'
import ReactionChips from './ReactionChips.vue'
import ReplyQuote from './ReplyQuote.vue'

const props = defineProps<{
  message: ChatMessageDto
  showName: boolean
  showAvatar: boolean
  /** Gruppenchat: dort ist „Gelesen von n“ sinnvoll. */
  group: boolean
  /** Moderator oder Admin: darf Nachrichten anderer löschen. Der Server prüft die Rolle des Absenders. */
  canDeleteForOthers?: boolean
  /** Antworten und Reagieren sind möglich. Im schreibgeschützten Chat sind Reaktionen nur Anzeige. */
  canInteract?: boolean
  /** Meine Nutzer-ID, damit das Zitat „Du“ statt des eigenen Namens zeigt. */
  meId?: string
}>()
const emit = defineEmits<{
  receipts: [seq: number]
  report: [seq: number]
  edit: [seq: number]
  delete: [seq: number]
  reply: [seq: number]
  react: [seq: number, emoji: string]
  reactions: [seq: number]
  jump: [seq: number]
  openImage: [seq: number]
}>()

const deletedText = computed(() => {
  if (props.message.deletedByModeration) return t('bubble.deletedByModeration')
  return props.message.isMine ? t('bubble.deletedByMe') : t('bubble.deleted')
})

const reactions = computed(() => props.message.reactions ?? [])
const myReactions = computed(() => reactions.value.filter((r) => r.mine).map((r) => r.emoji))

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
      <span>{{ t('bubble.blockedPerson') }}</span>
      <button
        type="button"
        class="min-h-11 px-1 font-semibold text-fg underline"
        @click="revealed = true"
      >
        {{ t('bubble.show') }}
      </button>
    </div>
  </div>

  <!-- Gelöscht: Platzhalter statt Text. Er sagt offen, wenn die Moderation gelöscht hat. -->
  <div
    v-else-if="message.isDeleted"
    class="flex items-end gap-1"
    :class="message.isMine ? 'justify-end' : ''"
    :data-testid="`message-${message.seq}`"
  >
    <WAvatar v-if="!message.isMine && showAvatar" :name="message.senderName" :size="32" />
    <div v-else-if="!message.isMine" class="w-8 shrink-0" />
    <div
      class="flex min-h-9 max-w-[80%] items-center gap-2 rounded-lg border border-dashed border-line px-3 py-1.5 text-sm text-fg-2 italic"
      role="status"
      data-testid="deleted-message"
    >
      <ChatIcon name="trash" :size="16" />
      <span>{{ deletedText }}</span>
    </div>
  </div>

  <div
    v-else-if="message.isMine"
    class="group flex items-end justify-end gap-1"
    :data-testid="`message-${message.seq}`"
  >
    <MessageMenu
      own
      :text="message.body"
      :sender-name="message.senderName"
      :edit-minutes="editMinutesLeft(message.createdAt)"
      can-delete
      :can-interact="canInteract"
      :my-reactions="myReactions"
      :has-reactions="reactions.length > 0"
      @edit="emit('edit', message.seq)"
      @delete="emit('delete', message.seq)"
      @reply="emit('reply', message.seq)"
      @react="emit('react', message.seq, $event)"
      @reactions="emit('reactions', message.seq)"
    />
    <div class="flex max-w-[80%] min-w-0 flex-col items-end">
      <div
        class="max-w-full min-w-0 rounded-[16px_16px_4px_16px] bg-primary-soft px-3 py-2 text-primary-soft-fg shadow-sm"
      >
        <ReplyQuote
          v-if="message.replyTo"
          :reply="message.replyTo"
          :me-id="meId"
          @jump="emit('jump', $event)"
        />
        <AttachmentView
          v-if="message.attachment"
          :conversation-id="message.conversationId"
          :seq="message.seq"
          :attachment="message.attachment"
          @open="emit('openImage', $event)"
        />
        <p v-if="message.body" class="text-[15px] leading-snug break-words whitespace-pre-wrap">
          {{ message.body }}
        </p>
        <div class="mt-0.5 flex items-center justify-end gap-1.5 text-[11px]">
          <span v-if="message.editedAt" class="italic" data-testid="edited-mark">{{
            t('bubble.edited')
          }}</span>
          <time>{{ formatClock(message.createdAt) }}</time>
          <MessageStatus v-if="message.status" :status="message.status" />
          <button
            v-if="group && (message.readCount ?? 0) > 0"
            type="button"
            class="min-h-6 font-bold underline"
            data-testid="read-by"
            @click="emit('receipts', message.seq)"
          >
            {{ t('bubble.readBy', { count: message.readCount ?? 0 }) }}
          </button>
        </div>
      </div>
      <ReactionChips
        v-if="reactions.length > 0"
        :reactions="reactions"
        :interactive="!!canInteract"
        align="end"
        @toggle="emit('react', message.seq, $event)"
      />
    </div>
  </div>

  <div v-else class="group flex items-end gap-1" :data-testid="`message-${message.seq}`">
    <!-- Avatar und Sprechblase bilden eine Zeile, die Reaktionen stehen darunter. So sitzt der Avatar an der Blase, nicht an den Reaktionen. -->
    <div class="flex max-w-[80%] min-w-0 flex-col items-start">
      <div class="flex min-w-0 items-end gap-1">
        <WAvatar v-if="showAvatar" :name="message.senderName" :size="32" />
        <div v-else class="w-8 shrink-0" />
        <div class="max-w-full min-w-0 rounded-[16px_16px_16px_4px] bg-surface px-3 py-2 shadow-sm">
          <p
            v-if="showName"
            class="text-xs font-bold text-fg"
            :class="message.attachment ? 'mb-1' : ''"
          >
            {{ message.senderName }}
          </p>
          <ReplyQuote
            v-if="message.replyTo"
            :reply="message.replyTo"
            :me-id="meId"
            @jump="emit('jump', $event)"
          />
          <AttachmentView
            v-if="message.attachment"
            :conversation-id="message.conversationId"
            :seq="message.seq"
            :attachment="message.attachment"
            @open="emit('openImage', $event)"
          />
          <p v-if="message.body" class="text-[15px] leading-snug break-words whitespace-pre-wrap">
            {{ message.body }}
          </p>
          <p class="mt-0.5 flex items-center justify-end gap-1.5 text-[11px] text-fg-2">
            <span v-if="message.editedAt" class="italic" data-testid="edited-mark">{{
              t('bubble.edited')
            }}</span>
            <time>{{ formatClock(message.createdAt) }}</time>
          </p>
        </div>
      </div>
      <ReactionChips
        v-if="reactions.length > 0"
        class="ml-9"
        :reactions="reactions"
        :interactive="!!canInteract"
        @toggle="emit('react', message.seq, $event)"
      />
    </div>
    <!-- Fremde Nachrichten lassen sich kopieren und melden, als Moderator auch löschen. Eigene nicht melden. -->
    <MessageMenu
      :text="message.body"
      :sender-name="message.senderName"
      :can-delete="canDeleteForOthers"
      :can-interact="canInteract"
      :my-reactions="myReactions"
      :has-reactions="reactions.length > 0"
      @report="emit('report', message.seq)"
      @delete="emit('delete', message.seq)"
      @reply="emit('reply', message.seq)"
      @react="emit('react', message.seq, $event)"
      @reactions="emit('reactions', message.seq)"
    />
  </div>
</template>
