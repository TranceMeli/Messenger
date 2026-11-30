<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref } from 'vue'
import type { ConversationSummary } from '@weeoo/models'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { useChatStore } from '@/stores/chat'
import ChatIcon from './ChatIcon.vue'

/**
 * Das Menü einer Unterhaltung: Anheften, Stummschalten, Archivieren, als gelesen markieren. In der Chat-Liste erscheint der
 * Knopf beim Hover oder Fokus, ein Rechtsklick öffnet das Menü ebenfalls. Auf Touch-Geräten ohne Hover gibt es das Menü im
 * Kopf des geöffneten Chats. Alle Wechsel sind sofort sichtbar und gehen bei einer Ablehnung zurück.
 */
const props = withDefaults(
  defineProps<{
    conversation: ConversationSummary
    /** „row“ in der Liste (nur bei Hover oder Fokus sichtbar), „header“ im Chat-Kopf (immer sichtbar). */
    variant?: 'row' | 'header'
  }>(),
  { variant: 'row' },
)
const emit = defineEmits<{
  /** Eine Meldung für Screenreader und Hinweise, etwa „Chat angeheftet“. */
  done: [message: string, undo?: () => void]
  error: [message: string]
}>()

const chat = useChatStore()
const open = ref(false)
const trigger = ref<HTMLButtonElement | null>(null)
const menu = ref<HTMLElement | null>(null)

const pinned = computed(() => !!props.conversation.pinnedAt)
const archived = computed(() => !!props.conversation.isArchived)
const pinsFull = computed(() => !pinned.value && chat.pinned.length >= chat.MAX_PINNED)
const hasUnread = computed(() => props.conversation.unreadCount > 0)

function close(restoreFocus = true) {
  open.value = false
  document.removeEventListener('pointerdown', onOutside, true)
  if (restoreFocus) trigger.value?.focus()
}

function onOutside(event: Event) {
  if (!menu.value?.contains(event.target as Node) && !trigger.value?.contains(event.target as Node))
    close(false)
}

async function openMenu() {
  if (open.value) return
  open.value = true
  document.addEventListener('pointerdown', onOutside, true)
  await nextTick()
  menu.value?.querySelector<HTMLElement>('[role="menuitem"]:not([aria-disabled="true"])')?.focus()
}

function toggle() {
  if (open.value) close()
  else void openMenu()
}

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.stopPropagation()
    close()
    return
  }
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault()
    const items = Array.from(menu.value?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? [])
    const index = items.indexOf(document.activeElement as HTMLElement)
    items[(index + (event.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length]?.focus()
  }
}

/**
 * Führt eine Aktion aus und meldet das Ergebnis. Der Fehlerfall zeigt die Meldung des Servers. In der Liste läuft die
 * Meldung über den Store, weil die Zeile nach dem Archivieren schon nicht mehr da ist. Im Chat-Kopf, der stehen bleibt,
 * genügt ein Ereignis.
 */
async function run(action: () => Promise<void>, message: string, undo?: () => void) {
  close(false)
  const tell = (m: string, u?: () => void) =>
    props.variant === 'row' ? chat.announce(m, u) : emit('done', m, u)
  const fail = (m: string) => (props.variant === 'row' ? chat.reportListError(m) : emit('error', m))
  try {
    await action()
    tell(message, undo)
  } catch (e) {
    fail(toFormError(e).message)
  }
}

const id = () => props.conversation.id

const togglePin = () =>
  run(
    () => chat.setPinned(id(), !pinned.value),
    pinned.value ? t('menu.unpinned') : t('menu.pinnedDone'),
  )

const toggleMute = () =>
  run(
    () => chat.setMuted(id(), !props.conversation.isMuted),
    props.conversation.isMuted ? t('menu.unmuted') : t('menu.mutedDone'),
  )

const toggleArchive = () => {
  const wasArchived = archived.value
  return run(
    () => chat.setArchived(id(), !wasArchived),
    wasArchived ? t('menu.unarchived') : t('menu.archivedDone'),
    // Rückgängig nur für das Archivieren: Zurückholen ist selbst die Gegenaktion.
    wasArchived ? undefined : () => void chat.setArchived(id(), false).catch(() => undefined),
  )
}

const markRead = () => run(() => chat.markConversationRead(id()), t('menu.markedRead'))

onBeforeUnmount(() => document.removeEventListener('pointerdown', onOutside, true))
defineExpose({ openMenu })
</script>

<template>
  <!-- In der Liste positioniert die Zeile das Menü (absolut), im Kopf steht es normal im Fluss. Beides braucht einen Bezug für die Auswahl. -->
  <div :class="variant === 'header' ? 'relative' : ''" @keydown="onKeydown">
    <button
      ref="trigger"
      type="button"
      class="grid place-items-center rounded-md text-fg-2 hover:bg-surface-3 focus-visible:opacity-100"
      :class="[
        variant === 'header'
          ? 'size-11 hover:bg-surface-2'
          : 'size-9 bg-surface opacity-100 shadow-sm [@media(hover:hover)]:opacity-0 [@media(hover:hover)]:group-focus-within:opacity-100 [@media(hover:hover)]:group-hover:opacity-100',
        open ? '!opacity-100' : '',
      ]"
      aria-haspopup="menu"
      :aria-expanded="open"
      :aria-label="t('menu.for', { title: conversation.title })"
      data-testid="conversation-menu"
      @click.stop.prevent="toggle"
    >
      <ChatIcon name="dots" :size="20" />
    </button>

    <div
      v-if="open"
      ref="menu"
      role="menu"
      :aria-label="t('menu.actionsFor', { title: conversation.title })"
      class="absolute right-0 top-full z-30 mt-1 w-64 rounded-lg border border-line bg-elevated p-1.5 shadow-lg"
    >
      <button
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2 aria-disabled:opacity-50"
        :aria-disabled="pinsFull"
        data-testid="menu-pin"
        @click="pinsFull ? undefined : togglePin()"
      >
        <ChatIcon name="pin" :size="18" />
        {{ pinned ? t('menu.unpin') : t('menu.pin') }}
        <span v-if="!pinned" class="ml-auto text-xs font-normal text-fg-2">{{
          pinsFull
            ? t('menu.pinsFull', { max: chat.MAX_PINNED })
            : t('menu.pinsLeft', { max: chat.MAX_PINNED })
        }}</span>
      </button>
      <button
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-mute"
        @click="toggleMute"
      >
        <ChatIcon name="bellOff" :size="18" />
        {{ conversation.isMuted ? t('menu.unmute') : t('menu.mute') }}
      </button>
      <button
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-archive"
        @click="toggleArchive"
      >
        <ChatIcon name="archive" :size="18" />
        {{ archived ? t('menu.unarchive') : t('menu.archive') }}
      </button>
      <button
        v-if="hasUnread"
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-read"
        @click="markRead"
      >
        <ChatIcon name="check" :size="18" />
        {{ t('menu.markRead') }}
      </button>
      <p v-if="pinsFull" class="px-3 pt-1 pb-1.5 text-xs text-fg-2" data-testid="pins-full">
        {{ t('menu.pinsFullHint', { max: chat.MAX_PINNED }) }}
      </p>
    </div>
  </div>
</template>
