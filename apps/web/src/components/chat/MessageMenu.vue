<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import ChatIcon from './ChatIcon.vue'

const props = defineProps<{ text: string; senderName: string }>()
const emit = defineEmits<{ report: [] }>()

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
  menu.value?.querySelector<HTMLElement>('[role="menuitem"]')?.focus()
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
    const items = Array.from(menu.value?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? [])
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
      :aria-label="`Menü für die Nachricht von ${senderName}`"
      data-testid="message-menu"
      @click="toggle"
    >
      <svg width="20" height="20" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
        <circle cx="5" cy="12" r="1.8" />
        <circle cx="12" cy="12" r="1.8" />
        <circle cx="19" cy="12" r="1.8" />
      </svg>
    </button>
    <span v-if="copied" class="sr-only" role="status">Kopiert</span>

    <div
      v-if="open"
      ref="menu"
      role="menu"
      aria-label="Nachrichtenmenü"
      class="absolute top-full right-0 z-20 mt-1 w-56 rounded-lg border border-line bg-elevated p-1.5 shadow-lg"
    >
      <button
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-copy"
        @click="copy"
      >
        Kopieren
      </button>
      <button
        type="button"
        role="menuitem"
        class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium text-danger-fg hover:bg-surface-2 focus-visible:bg-surface-2"
        data-testid="menu-report"
        @click="report"
      >
        <ChatIcon name="alert" :size="18" />
        Nachricht melden
      </button>
    </div>
  </div>
</template>
