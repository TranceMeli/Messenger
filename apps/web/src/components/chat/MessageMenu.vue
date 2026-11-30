<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { t } from '@/i18n'
import { REACTION_EMOJIS, reactionName } from '@/lib/reactions'
import ChatIcon from './ChatIcon.vue'

const props = withDefaults(
  defineProps<{
    text: string
    senderName: string
    /** Eigene Nachricht: Bearbeiten und Löschen statt Melden. */
    own?: boolean
    /** Wie viele Minuten das Bearbeiten noch offen ist. 0 blendet den Eintrag aus. */
    editMinutes?: number
    /** Eigene Nachricht oder als Moderator die einer niedrigeren Rolle: für alle löschen. */
    canDelete?: boolean
    /** Antworten und Reagieren. Nur, wo man schreiben darf. */
    canInteract?: boolean
    /** Meine Reaktionen auf diese Nachricht, damit die Leiste sie als gesetzt zeigt. */
    myReactions?: string[]
    /** Es gibt Reaktionen: „Wer hat reagiert?“ wird angeboten. */
    hasReactions?: boolean
  }>(),
  {
    own: false,
    editMinutes: 0,
    canDelete: false,
    canInteract: false,
    myReactions: () => [],
    hasReactions: false,
  },
)
const emit = defineEmits<{
  report: []
  edit: []
  delete: []
  reply: []
  react: [emoji: string]
  reactions: []
}>()

// Reaktionen gehören zum Menü: Alle Einträge, auch die Leiste, lassen sich mit den Pfeiltasten erreichen.
const ITEM = '[role="menuitem"], [role="menuitemcheckbox"]'

const open = ref(false)
const copied = ref(false)
const trigger = ref<HTMLButtonElement | null>(null)
const menu = ref<HTMLElement | null>(null)
let copiedTimer: ReturnType<typeof setTimeout> | undefined

function close(restoreFocus = true) {
  open.value = false
  document.removeEventListener('pointerdown', onOutside, true)
  if (restoreFocus) trigger.value?.focus()
}

function onOutside(event: Event) {
  if (!menu.value?.contains(event.target as Node) && !trigger.value?.contains(event.target as Node))
    close(false)
}

async function toggle() {
  if (open.value) return close()
  open.value = true
  document.addEventListener('pointerdown', onOutside, true)
  await nextTick()
  menu.value?.querySelector<HTMLElement>(ITEM)?.focus()
}

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.stopPropagation()
    close()
    return
  }
  // Pfeiltasten wandern durch die Einträge, wie bei einem Menü üblich.
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault()
    const items = Array.from(menu.value?.querySelectorAll<HTMLElement>(ITEM) ?? [])
    const index = items.indexOf(document.activeElement as HTMLElement)
    const next = event.key === 'ArrowDown' ? index + 1 : index - 1
    items[(next + items.length) % items.length]?.focus()
  }
}

async function copy() {
  try {
    await navigator.clipboard.writeText(props.text)
    copied.value = true
    clearTimeout(copiedTimer)
    copiedTimer = setTimeout(() => (copied.value = false), 2000)
  } catch {
    // Ohne Zugriff auf die Zwischenablage bleibt es beim Auswählen und Kopieren von Hand.
  }
  close()
}

function report() {
  close(false)
  emit('report')
}

function edit() {
  close(false)
  emit('edit')
}

function reply() {
  close(false)
  emit('reply')
}

function react(emoji: string) {
  close(false)
  emit('react', emoji)
}

function showReactions() {
  close(false)
  emit('reactions')
}

function remove() {
  close(false)
  emit('delete')
}

onBeforeUnmount(() => {
  document.removeEventListener('pointerdown', onOutside, true)
  clearTimeout(copiedTimer)
})
</script>

<template>
  <div class="relative self-center" @keydown="onKeydown">
    <!-- Beim Hover oder Fokus sichtbar. Auf Touch-Geräten ohne Hover bleibt der Knopf stets sichtbar. -->
    <button
      ref="trigger"
      type="button"
      class="grid size-11 place-items-center rounded-md text-fg-2 opacity-100 hover:bg-surface-2 focus-visible:opacity-100 [@media(hover:hover)]:opacity-0 [@media(hover:hover)]:group-focus-within:opacity-100 [@media(hover:hover)]:group-hover:opacity-100"
      :class="open ? '!opacity-100 bg-surface-2' : ''"
      aria-haspopup="menu"
      :aria-expanded="open"
      :aria-label="t('msgMenu.for', { name: senderName })"
      data-testid="message-menu"
      @click="toggle"
    >
      <svg width="20" height="20" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
        <circle cx="5" cy="12" r="1.8" />
        <circle cx="12" cy="12" r="1.8" />
        <circle cx="19" cy="12" r="1.8" />
      </svg>
    </button>
    <span v-if="copied" class="sr-only" role="status">{{ t('msgMenu.copied') }}</span>

    <div
      v-if="open"
      ref="menu"
      role="menu"
      :aria-label="t('msgMenu.label')"
      class="absolute top-full z-20 mt-1 w-60 rounded-lg border border-line bg-elevated p-1.5 shadow-lg"
      :class="own ? 'left-0' : 'right-0'"
    >
      <!-- Reaktionsleiste: feste Auswahl, „gesetzt“ mit Rand und Haken, nicht nur mit Farbe. -->
      <div
        v-if="canInteract"
        class="mb-1 flex justify-between gap-1 px-1 pt-1"
        role="group"
        :aria-label="t('msgMenu.react')"
        data-testid="reaction-bar"
      >
        <button
          v-for="emoji in REACTION_EMOJIS"
          :key="emoji"
          type="button"
          role="menuitemcheckbox"
          class="grid size-11 place-items-center rounded-full text-2xl hover:bg-surface-2 focus-visible:bg-surface-2"
          :class="
            myReactions.includes(emoji) ? 'border-2 border-select-border bg-primary-soft' : ''
          "
          :aria-checked="myReactions.includes(emoji)"
          :aria-label="reactionName(emoji)"
          :data-testid="`react-${emoji}`"
          @click="react(emoji)"
        >
          <span aria-hidden="true">{{ emoji }}</span>
        </button>
      </div>
      <button
        v-if="canInteract"
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-reply"
        @click="reply"
      >
        <ChatIcon name="reply" :size="18" />
        {{ t('msgMenu.reply') }}
      </button>
      <button
        v-if="hasReactions"
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-reactions"
        @click="showReactions"
      >
        <ChatIcon name="smile" :size="18" />
        {{ t('msgMenu.whoReacted') }}
      </button>
      <button
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-copy"
        @click="copy"
      >
        <ChatIcon name="copy" :size="18" />
        {{ t('msgMenu.copy') }}
      </button>
      <button
        v-if="own && editMinutes > 0"
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-edit"
        @click="edit"
      >
        <ChatIcon name="edit" :size="18" />
        {{ t('msgMenu.edit') }}
        <span class="ml-auto text-xs font-normal text-fg-2">{{
          t('msgMenu.minutesLeft', { count: editMinutes })
        }}</span>
      </button>
      <button
        v-if="!own"
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium text-danger-fg hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-report"
        @click="report"
      >
        <ChatIcon name="alert" :size="18" />
        {{ t('msgMenu.report') }}
      </button>
      <button
        v-if="canDelete"
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium text-danger-fg hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-delete"
        @click="remove"
      >
        <ChatIcon name="trash" :size="18" />
        {{ t('msgMenu.deleteForAll') }}
        <span v-if="!own" class="ml-auto text-xs font-normal text-fg-2">{{
          t('msgMenu.moderation')
        }}</span>
      </button>
    </div>
  </div>
</template>
