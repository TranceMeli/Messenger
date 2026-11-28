<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import ChatIcon from '@/components/chat/ChatIcon.vue'
import ChatInfoPanel from '@/components/chat/ChatInfoPanel.vue'
import ChatList from '@/components/chat/ChatList.vue'
import ChatPane from '@/components/chat/ChatPane.vue'
import { useChatStore } from '@/stores/chat'

const chat = useChatStore()
const route = useRoute()
const router = useRouter()

const listRef = ref<InstanceType<typeof ChatList> | null>(null)
/** Aus der Suche: Nummer der Nachricht, zu der der Chat springen soll (?m=…). */
const focusSeq = computed(() => {
  const m = Number(route.query.m)
  return Number.isInteger(m) && m > 0 ? m : null
})

const conversationId = computed(() =>
  typeof route.params.id === 'string' ? route.params.id : null,
)
const current = computed(() =>
  conversationId.value ? chat.summary(conversationId.value) : undefined,
)
const offline = computed(
  () => chat.connectionState === 'reconnecting' || chat.connectionState === 'disconnected',
)

function onVisibility() {
  chat.setVisible(document.visibilityState !== 'hidden')
}

/** Strg+K (Mac: Cmd+K) springt ins Suchfeld, wie in vielen Chat-Programmen. */
function onKeydown(e: KeyboardEvent) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
    e.preventDefault()
    listRef.value?.focusSearch()
  }
}

onMounted(() => {
  document.addEventListener('visibilitychange', onVisibility)
  document.addEventListener('keydown', onKeydown)
  void chat.loadList()
})
onBeforeUnmount(() => {
  document.removeEventListener('visibilitychange', onVisibility)
  document.removeEventListener('keydown', onKeydown)
})

// Verliert man den Zugriff auf die geöffnete Unterhaltung (Austritt, Entfernung), geht es zurück zur Liste.
watch(
  () => chat.lostAccessTo,
  (id) => {
    if (id && id === conversationId.value) void router.replace('/chats')
  },
)
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col" data-testid="chats-view">
    <!-- Offline: Vertrauen schaffen, statt still zu veralten. -->
    <div
      v-if="offline"
      class="flex items-center gap-2.5 bg-warning-bg px-4 py-2.5 text-[13px] font-semibold text-warning-fg"
      role="status"
      data-testid="offline-banner"
    >
      <ChatIcon name="wifiOff" :size="18" />
      Keine Verbindung. Wird erneut versucht …
    </div>

    <div class="flex min-h-0 flex-1">
      <!-- Compact: Liste oder Chat. Ab Medium nebeneinander. -->
      <aside
        class="min-h-0 w-full flex-col bg-surface medium:w-[320px] medium:shrink-0 medium:border-r medium:border-divider expanded:w-[340px]"
        :class="conversationId ? 'hidden medium:flex' : 'flex'"
      >
        <h1 class="px-5 pt-4 pb-3 text-2xl font-bold tracking-tight">Chats</h1>
        <ChatList ref="listRef" />
      </aside>

      <main
        class="min-h-0 min-w-0 flex-1 flex-col"
        :class="conversationId ? 'flex' : 'hidden medium:flex'"
      >
        <ChatPane
          v-if="conversationId"
          :key="conversationId"
          :conversation-id="conversationId"
          :focus-seq="focusSeq"
        />
        <div
          v-else
          class="flex flex-1 flex-col items-center justify-center gap-2 p-6 text-center text-fg-2"
          data-testid="no-chat-selected"
        >
          <ChatIcon name="chat" :size="40" />
          <p class="text-lg font-semibold text-fg">Wähle eine Unterhaltung</p>
          <p class="max-w-xs text-sm">
            Links siehst du deine Chats. Wähle einen aus, um zu lesen und zu schreiben.
          </p>
        </div>
      </main>

      <!-- Large: Gruppeninfo bleibt sichtbar. -->
      <div v-if="current?.type === 'Group'" class="hidden large:flex">
        <ChatInfoPanel :conversation="current" />
      </div>
    </div>
  </div>
</template>
