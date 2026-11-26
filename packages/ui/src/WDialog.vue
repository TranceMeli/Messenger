<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref, useId, watch } from 'vue'

const props = defineProps<{ open: boolean; title: string }>()
const emit = defineEmits<{ close: [] }>()

const titleId = useId()
const panel = ref<HTMLElement | null>(null)
// Wer den Dialog geöffnet hat, bekommt beim Schließen den Fokus zurück (sonst springt er an den Seitenanfang).
let opener: HTMLElement | null = null

const FOCUSABLE =
  'button:not([disabled]), [href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'

function focusables(): HTMLElement[] {
  return Array.from(panel.value?.querySelectorAll<HTMLElement>(FOCUSABLE) ?? [])
}

watch(
  () => props.open,
  async (open) => {
    if (open) {
      opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
      await nextTick()
      // Bei Entscheidungen mit Folgen landet der Fokus auf dem ersten Knopf, der Ausgang ist per Tab erreichbar.
      const preferred = panel.value?.querySelector<HTMLElement>('[data-autofocus]')
      ;(preferred ?? focusables()[0] ?? panel.value)?.focus()
    } else {
      opener?.focus()
      opener = null
    }
  },
  { immediate: true, flush: 'post' },
)

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.stopPropagation()
    emit('close')
    return
  }
  if (event.key !== 'Tab') return

  // Fokus-Falle: Tab wandert im Dialog im Kreis, damit man nicht hinter dem Hintergrund landet.
  const items = focusables()
  if (items.length === 0) {
    event.preventDefault()
    return
  }
  const first = items[0]!
  const last = items[items.length - 1]!
  const active = document.activeElement
  if (event.shiftKey && (active === first || active === panel.value)) {
    event.preventDefault()
    last.focus()
  } else if (!event.shiftKey && active === last) {
    event.preventDefault()
    first.focus()
  }
}

onBeforeUnmount(() => opener?.focus())
</script>

<template>
  <div
    v-if="open"
    class="fixed inset-0 z-50 flex items-end justify-center bg-black/50 p-4 sm:items-center"
    data-testid="dialog-backdrop"
    @click.self="emit('close')"
  >
    <div
      ref="panel"
      role="dialog"
      aria-modal="true"
      :aria-labelledby="titleId"
      tabindex="-1"
      class="w-full max-w-md rounded-lg bg-surface p-6 shadow-xl outline-none"
      @keydown="onKeydown"
    >
      <h2 :id="titleId" class="mb-3 text-xl font-bold tracking-tight">{{ title }}</h2>
      <div class="text-[15px] text-fg-2">
        <slot />
      </div>
      <div class="mt-6 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
        <slot name="actions" />
      </div>
    </div>
  </div>
</template>
