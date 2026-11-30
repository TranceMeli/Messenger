<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { t } from '@/i18n'
import type { TimelineItem } from '@/lib/chatFormat'
import ChatIcon from './ChatIcon.vue'
import LocalBubble from './LocalBubble.vue'
import MessageBubble from './MessageBubble.vue'

const props = defineProps<{
  items: TimelineItem[]
  group: boolean
  hasMoreOlder: boolean
  loadingOlder: boolean
  canDeleteForOthers?: boolean
  /** Antworten und Reagieren sind möglich (nicht schreibgeschützt). */
  canInteract?: boolean
  meId?: string
}>()
const emit = defineEmits<{
  loadOlder: []
  receipts: [seq: number]
  report: [seq: number]
  edit: [seq: number]
  delete: [seq: number]
  reply: [seq: number]
  react: [seq: number, emoji: string]
  reactions: [seq: number]
  jump: [seq: number]
  openImage: [seq: number]
  cancelUpload: [id: string]
  replaceFile: [id: string]
  retry: [id: string]
  discard: [id: string]
  atBottom: [value: boolean]
}>()

const scroller = ref<HTMLElement | null>(null)
const atBottom = ref(true)
/** Nachrichten, die dazukamen, während der Nutzer weiter oben las. */
const missed = ref(0)

const NEAR_BOTTOM_PX = 80
const NEAR_TOP_PX = 160

function isNearBottom(el: HTMLElement) {
  return el.scrollHeight - el.scrollTop - el.clientHeight < NEAR_BOTTOM_PX
}

function scrollToBottom() {
  const el = scroller.value
  if (!el) return
  el.scrollTop = el.scrollHeight
  setAtBottom(true)
}

function setAtBottom(value: boolean) {
  if (atBottom.value !== value) {
    atBottom.value = value
    emit('atBottom', value)
  }
  if (value) missed.value = 0
}

function onScroll() {
  const el = scroller.value
  if (!el) return
  setAtBottom(isNearBottom(el))
  if (el.scrollTop < NEAR_TOP_PX && props.hasMoreOlder && !props.loadingOlder) emit('loadOlder')
}

const messageCount = computed(
  () => props.items.filter((i) => i.kind === 'message' || i.kind === 'local').length,
)
const keyOf = (item: TimelineItem | undefined) => item?.key

// Beim Eintreffen neuer Einträge: unten bleiben, wenn man unten war, sonst die Scrollposition halten und mitzählen.
// Beim Blättern nach oben (neue Einträge vorn) bleibt der Ausschnitt stehen, der Inhalt wächst nach oben.
watch(
  () => props.items,
  async (next, previous) => {
    const el = scroller.value
    if (!el) return
    const hadItems = previous.length > 0
    const prependedAt =
      previous.length > 0 ? next.findIndex((i) => keyOf(i) === keyOf(previous[0])) : -1
    const heightBefore = el.scrollHeight
    const wasAtBottom = atBottom.value
    const added = next.length - previous.length
    await nextTick()

    if (!hadItems) {
      // Erstes Laden: zum „Neue Nachrichten“-Trenner springen, sonst ans Ende.
      const divider = el.querySelector('[data-testid="unread-divider"]')
      if (divider) {
        divider.scrollIntoView({ block: 'start' })
        setAtBottom(isNearBottom(el))
      } else {
        scrollToBottom()
      }
    } else if (prependedAt > 0) {
      el.scrollTop += el.scrollHeight - heightBefore
    } else if (wasAtBottom || next.at(-1)?.kind === 'local') {
      scrollToBottom()
    } else if (added > 0) {
      missed.value += added
    }
  },
)

onMounted(() => {
  if (props.items.length > 0) scrollToBottom()
})

/**
 * Springt zu einer Nachricht und hebt sie kurz hervor. Gibt zurück, ob sie im Verlauf steht. Die Bewegung entfällt, wenn
 * das System weniger Animation wünscht.
 */
function scrollToMessage(seq: number): boolean {
  const target = scroller.value?.querySelector<HTMLElement>(`[data-testid="message-${seq}"]`)
  if (!target) return false
  const calm = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
  target.scrollIntoView({ block: 'center', behavior: calm ? 'auto' : 'smooth' })
  target.classList.add('ring-2', 'ring-focus', 'rounded-lg')
  setTimeout(() => target.classList.remove('ring-2', 'ring-focus', 'rounded-lg'), 1600)
  return true
}

defineExpose({ scrollToBottom, scrollToMessage })
</script>

<template>
  <div class="relative min-h-0 flex-1">
    <!-- Live-Region: Screenreader lesen neu hinzukommende Nachrichten vor, nicht den ganzen Verlauf. -->
    <div
      ref="scroller"
      role="log"
      aria-live="polite"
      aria-relevant="additions"
      :aria-label="t('msgList.label')"
      tabindex="0"
      class="flex h-full flex-col gap-1.5 overflow-y-auto px-3 py-3 outline-none focus-visible:ring-2 focus-visible:ring-focus"
      data-testid="message-list"
      @scroll.passive="onScroll"
    >
      <p v-if="loadingOlder" class="self-center py-1 text-xs text-fg-2" role="status">
        {{ t('msgList.loadingOlder') }}
      </p>

      <template v-for="item in items" :key="item.key">
        <div v-if="item.kind === 'day'" class="self-center py-1 text-xs font-medium text-fg-2">
          {{ item.label }}
        </div>

        <div
          v-else-if="item.kind === 'unread'"
          class="my-1 flex items-center gap-3"
          role="separator"
          :aria-label="t('msgList.newMessages')"
          data-testid="unread-divider"
        >
          <div class="h-px flex-1 bg-primary" />
          <span class="text-xs font-semibold text-primary-soft-fg">{{
            t('msgList.newMessages')
          }}</span>
          <div class="h-px flex-1 bg-primary" />
        </div>

        <MessageBubble
          v-else-if="item.kind === 'message'"
          :message="item.message"
          :show-name="item.showName"
          :show-avatar="item.showAvatar"
          :group="group"
          :can-delete-for-others="canDeleteForOthers"
          :can-interact="canInteract"
          :me-id="meId"
          :class="item.showName || item.message.isMine ? 'mt-0.5' : ''"
          @receipts="emit('receipts', $event)"
          @report="emit('report', $event)"
          @edit="emit('edit', $event)"
          @delete="emit('delete', $event)"
          @reply="emit('reply', $event)"
          @react="(seq, emoji) => emit('react', seq, emoji)"
          @reactions="emit('reactions', $event)"
          @jump="emit('jump', $event)"
          @open-image="emit('openImage', $event)"
        />

        <LocalBubble
          v-else
          :message="item.message"
          @retry="emit('retry', item.message.id)"
          @cancel="emit('cancelUpload', item.message.id)"
          @replace="emit('replaceFile', item.message.id)"
          @discard="emit('discard', item.message.id)"
        />
      </template>

      <slot name="footer" />
    </div>

    <!-- Schwebt über dem Verlauf. Zeigt, wie viele Nachrichten unten dazukamen. -->
    <button
      v-if="!atBottom && messageCount > 0"
      type="button"
      class="absolute right-4 bottom-3 flex min-h-11 items-center gap-1.5 rounded-full border border-line bg-surface px-3.5 text-sm font-semibold text-fg shadow-lg"
      data-testid="to-bottom"
      @click="scrollToBottom"
    >
      <ChatIcon name="down" :size="18" />
      {{ t('msgList.toBottom') }}
      <span
        v-if="missed > 0"
        class="grid h-[22px] min-w-[22px] place-items-center rounded-full bg-primary px-1.5 text-xs font-bold text-on-primary"
        data-testid="missed-count"
      >
        {{ missed }}
      </span>
    </button>
  </div>
</template>
