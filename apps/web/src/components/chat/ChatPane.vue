<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { WAlert, WAvatar, WButton } from '@weeoo/ui'
import { buildTimeline } from '@/lib/chatFormat'
import { topicStyle } from '@/lib/topics'
import { useChatStore } from '@/stores/chat'
import ChatIcon from './ChatIcon.vue'
import Composer from './Composer.vue'
import MessageList from './MessageList.vue'
import ReportDialog, { type ReportedMessage } from '../ReportDialog.vue'
import ReceiptsDialog from './ReceiptsDialog.vue'
import TypingIndicator from './TypingIndicator.vue'

const props = defineProps<{ conversationId: string }>()
const chat = useChatStore()

const summary = computed(() => chat.summary(props.conversationId))
const thread = computed(() => chat.thread(props.conversationId))
const isGroup = computed(() => summary.value?.type === 'Group')
const topic = computed(() => topicStyle(summary.value?.topic ?? 'General'))
const typingNames = computed(() => Object.values(thread.value.typing))
const receiptSeq = ref<number | null>(null)
const reporting = ref<{ message: ReportedMessage; name: string } | null>(null)
const notice = ref<string | null>(null)
let noticeTimer: ReturnType<typeof setTimeout> | undefined

/** Öffnet den Melden-Dialog für eine fremde Nachricht. Bei privaten Nachrichten steht dabei, wer sie sehen wird. */
function reportMessage(seq: number) {
  const message = thread.value.messages.find((m) => m.seq === seq)
  if (!message || !summary.value) return
  reporting.value = {
    name: message.senderName,
    message: {
      conversationId: props.conversationId,
      seq,
      text: message.body,
      privateVia: isGroup.value
        ? null
        : (summary.value.sharedGroupName ?? 'der gemeinsamen Gruppe'),
    },
  }
}

function onReported() {
  reporting.value = null
  notice.value = 'Danke. Deine Meldung ist bei den Moderatoren angekommen.'
  clearTimeout(noticeTimer)
  noticeTimer = setTimeout(() => (notice.value = null), 8000)
}
const muteError = ref<string | null>(null)

const items = computed(() =>
  buildTimeline(
    thread.value.messages,
    thread.value.pending,
    chat.firstUnreadSeq(props.conversationId),
  ),
)
const isEmpty = computed(
  () =>
    thread.value.loaded && thread.value.messages.length === 0 && thread.value.pending.length === 0,
)

const subtitle = computed(() => {
  if (typingNames.value.length > 0) return `${typingNames.value[0]} schreibt …`
  if (summary.value && !summary.value.canWrite) return 'Nur lesen'
  if (isGroup.value) return 'Gruppenchat'
  return summary.value?.sharedGroupName
    ? `Gemeinsame Gruppe: ${summary.value.sharedGroupName}`
    : 'Privater Chat'
})

// Öffnen und Schließen: Der Store lädt den Verlauf und markiert als gelesen, sobald man ihn sieht.
watch(
  () => props.conversationId,
  (id, old) => {
    if (old) chat.closeConversation(old)
    void chat.openConversation(id)
  },
  { immediate: true },
)
onBeforeUnmount(() => {
  chat.closeConversation(props.conversationId)
  clearTimeout(noticeTimer)
})

async function toggleMute() {
  if (!summary.value) return
  muteError.value = null
  try {
    await chat.setMuted(summary.value.id, !summary.value.isMuted)
  } catch {
    muteError.value = 'Die Stummschaltung konnte nicht geändert werden.'
  }
}

const sayHello = () => void chat.send(props.conversationId, 'Hallo 👋')
</script>

<template>
  <section
    v-if="summary"
    class="flex min-h-0 flex-1 flex-col bg-app"
    :aria-label="`Chat: ${summary.title}`"
  >
    <header class="flex items-center gap-1 border-b border-divider bg-surface px-2 py-2">
      <RouterLink
        to="/chats"
        class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-surface-2 medium:hidden"
        aria-label="Zurück zur Chat-Liste"
        data-testid="back"
      >
        <ChatIcon name="back" :size="24" />
      </RouterLink>
      <WAvatar
        :name="summary.title"
        :shape="isGroup ? 'rounded' : 'circle'"
        :size="44"
        :background="isGroup ? topic.background : undefined"
        :foreground="isGroup ? topic.foreground : undefined"
      />
      <div class="min-w-0 flex-1 pl-1.5">
        <h2 class="truncate text-base font-semibold" data-testid="chat-title">
          {{ summary.title }}
        </h2>
        <p class="flex items-center gap-1.5 truncate text-xs text-fg-2" data-testid="chat-subtitle">
          {{ subtitle }}
          <span
            v-if="summary.isQuiet"
            class="inline-flex items-center gap-1 rounded-full bg-surface-2 px-2 py-0.5 text-[11px] font-semibold"
          >
            <ChatIcon name="moon" :size="11" /> Ruhig
          </span>
        </p>
      </div>
      <button
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-surface-2"
        :class="summary.isMuted ? 'bg-primary-soft' : ''"
        :aria-pressed="summary.isMuted"
        :aria-label="summary.isMuted ? 'Stummschaltung aufheben' : 'Stummschalten'"
        data-testid="mute-toggle"
        @click="toggleMute"
      >
        <ChatIcon name="bellOff" :size="22" />
      </button>
      <RouterLink
        v-if="summary.groupId"
        :to="`/groups/${summary.groupId}`"
        class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-surface-2 large:hidden"
        aria-label="Gruppeninfo"
        data-testid="group-info"
      >
        <ChatIcon name="info" :size="22" />
      </RouterLink>
    </header>

    <WAlert v-if="muteError" class="m-2">{{ muteError }}</WAlert>
    <WAlert v-if="notice" variant="success" class="m-2" data-testid="report-notice">{{
      notice
    }}</WAlert>

    <!-- Laden: Skelett statt eines Sprungs -->
    <div
      v-if="thread.loading && !thread.loaded"
      class="flex min-h-0 flex-1 flex-col justify-end gap-3 p-3"
      role="status"
      aria-label="Nachrichten werden geladen"
    >
      <div
        v-for="i in 4"
        :key="i"
        class="h-14 animate-pulse rounded-lg bg-surface-3"
        :class="i % 2 ? 'w-3/5 self-start' : 'w-2/5 self-end'"
      />
    </div>

    <div
      v-else-if="thread.error && !thread.loaded"
      class="flex flex-1 flex-col items-center justify-center gap-3 p-6 text-center"
      role="alert"
    >
      <div class="grid size-16 place-items-center rounded-xl bg-danger-bg text-danger-fg">
        <ChatIcon name="alert" :size="30" />
      </div>
      <p class="text-lg font-bold">Nachrichten konnten nicht geladen werden</p>
      <p class="max-w-xs text-sm text-fg-2">{{ thread.error }}</p>
      <WButton data-testid="reload-thread" @click="chat.loadLatest(conversationId)"
        >Erneut versuchen</WButton
      >
    </div>

    <div
      v-else-if="isEmpty"
      class="flex flex-1 flex-col items-center justify-center gap-3 p-6 text-center"
      data-testid="empty-chat"
    >
      <div class="grid size-16 place-items-center rounded-xl bg-primary-soft text-primary-soft-fg">
        <ChatIcon name="chat" :size="30" />
      </div>
      <p class="text-lg font-bold">Noch keine Nachrichten</p>
      <p class="max-w-xs text-sm text-fg-2">
        Schreib die erste Nachricht an „{{ summary.title }}“ und stell dich kurz vor.
      </p>
      <p v-if="summary.sharedGroupName" class="text-xs text-fg-2" data-testid="shared-group">
        Ihr kennt euch aus „{{ summary.sharedGroupName }}“.
      </p>
      <WButton v-if="summary.canWrite" variant="secondary" data-testid="say-hello" @click="sayHello"
        >Hallo sagen 👋</WButton
      >
    </div>

    <MessageList
      v-else
      :items="items"
      :group="isGroup"
      :has-more-older="thread.hasMoreOlder"
      :loading-older="thread.loadingOlder"
      @load-older="chat.loadOlder(conversationId)"
      @receipts="receiptSeq = $event"
      @report="reportMessage"
      @retry="chat.retry(conversationId, $event)"
      @discard="chat.discard(conversationId, $event)"
      @at-bottom="chat.setAtBottom($event)"
    >
      <template #footer><TypingIndicator :names="typingNames" /></template>
    </MessageList>

    <WAlert v-if="thread.error && thread.loaded" class="mx-2 mb-2" variant="info">{{
      thread.error
    }}</WAlert>

    <Composer
      v-if="summary.canWrite"
      :conversation-id="conversationId"
      @send="chat.send(conversationId, $event)"
      @typing="chat.typing(conversationId)"
    />
    <!-- Schreibgeschützt: kein Grund genannt. Der Text ist für „Gruppe weg“ und „blockiert“ derselbe. -->
    <div v-else class="border-t border-divider bg-surface px-4 pt-3 pb-4" data-testid="read-only">
      <div class="flex items-start gap-2.5 rounded-lg bg-surface-2 p-3" role="status">
        <ChatIcon name="lock" :size="20" class="mt-0.5 shrink-0 text-fg-2" />
        <div>
          <p class="text-sm font-semibold">Du kannst hier nicht mehr schreiben</p>
          <p class="text-[13px] text-fg-2">Der bisherige Verlauf bleibt für dich lesbar.</p>
        </div>
      </div>
    </div>

    <ReceiptsDialog
      :conversation-id="conversationId"
      :seq="receiptSeq"
      @close="receiptSeq = null"
    />
    <ReportDialog
      v-if="reporting"
      :open="true"
      :name="reporting.name"
      :message="reporting.message"
      @close="reporting = null"
      @reported="onReported"
    />
  </section>

  <section
    v-else
    class="flex flex-1 items-center justify-center p-6 text-center text-fg-2"
    data-testid="chat-missing"
  >
    <p v-if="chat.listLoaded">Diese Unterhaltung gibt es für dich nicht.</p>
    <p v-else role="status">Wird geladen …</p>
  </section>
</template>
