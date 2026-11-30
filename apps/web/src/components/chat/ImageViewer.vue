<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref, watch } from 'vue'
import { t } from '@/i18n'
import { WButton } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { downloadAttachment, loadAttachmentUrl } from '@/lib/mediaCache'
import ChatIcon from './ChatIcon.vue'

/**
 * Die Bildansicht im Vollbild: Esc oder ein Tipp auf den Hintergrund schließen, der Fokus bleibt im Dialog und kehrt
 * danach an die Stelle zurück, von der aus er geöffnet wurde. Zeigt das Original, nicht die Vorschau.
 */
const props = defineProps<{
  open: boolean
  conversationId: string
  seq: number | null
  fileName: string
  caption?: string
  /** Wer es geschickt hat und wann, für die Kopfzeile. */
  meta?: string
}>()
const emit = defineEmits<{ close: [] }>()

const url = ref<string | null>(null)
const error = ref<string | null>(null)
const panel = ref<HTMLElement | null>(null)
let opener: HTMLElement | null = null

watch(
  () => [props.open, props.seq] as const,
  async ([open, seq]) => {
    url.value = null
    error.value = null
    if (!open || seq === null) {
      opener?.focus()
      opener = null
      return
    }
    opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    await nextTick()
    panel.value?.querySelector<HTMLElement>('[data-autofocus]')?.focus()
    try {
      url.value = await loadAttachmentUrl(props.conversationId, seq, false)
    } catch (e) {
      error.value = toFormError(e).message
    }
  },
  { immediate: true },
)

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.stopPropagation()
    emit('close')
    return
  }
  if (event.key !== 'Tab') return
  // Fokus-Falle wie im Dialog: Tab wandert im Kreis zwischen Schließen und Herunterladen.
  const items = Array.from(
    panel.value?.querySelectorAll<HTMLElement>('button:not([disabled])') ?? [],
  )
  if (items.length === 0) return
  const first = items[0]!
  const last = items[items.length - 1]!
  if (event.shiftKey && document.activeElement === first) {
    event.preventDefault()
    last.focus()
  } else if (!event.shiftKey && document.activeElement === last) {
    event.preventDefault()
    first.focus()
  }
}

async function download() {
  if (props.seq === null) return
  try {
    await downloadAttachment(props.conversationId, props.seq, props.fileName)
  } catch (e) {
    error.value = toFormError(e).message
  }
}

onBeforeUnmount(() => opener?.focus())
</script>

<template>
  <div
    v-if="open"
    ref="panel"
    class="fixed inset-0 z-50 flex flex-col bg-black text-white"
    role="dialog"
    aria-modal="true"
    :aria-label="t('viewer.image', { name: fileName })"
    data-testid="image-viewer"
    @keydown="onKeydown"
  >
    <div class="flex items-center gap-2 px-2 py-2">
      <button
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-white/10 focus-visible:ring-2 focus-visible:ring-white"
        :aria-label="t('common.close')"
        data-autofocus
        data-testid="viewer-close"
        @click="emit('close')"
      >
        <ChatIcon name="close" :size="24" />
      </button>
      <div class="min-w-0 flex-1">
        <p class="truncate text-[15px] font-semibold">{{ fileName }}</p>
        <p v-if="meta" class="truncate text-xs opacity-75">{{ meta }}</p>
      </div>
      <button
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-white/10 focus-visible:ring-2 focus-visible:ring-white"
        :aria-label="t('viewer.download')"
        data-testid="viewer-download"
        @click="download"
      >
        <ChatIcon name="download" :size="24" />
      </button>
    </div>

    <!-- Ein Tipp neben das Bild schließt. Das Bild selbst fängt den Tipp ab. -->
    <div class="flex min-h-0 flex-1 items-center justify-center p-2" @click.self="emit('close')">
      <img
        v-if="url"
        :src="url"
        :alt="fileName"
        class="max-h-full max-w-full object-contain"
        data-testid="viewer-image"
      />
      <div v-else-if="error" class="flex flex-col items-center gap-3 text-center" role="alert">
        <ChatIcon name="alert" :size="36" />
        <p>{{ error }}</p>
        <WButton variant="secondary" @click="emit('close')">{{ t('common.close') }}</WButton>
      </div>
      <p v-else class="text-sm opacity-75" role="status">{{ t('viewer.loading') }}</p>
    </div>

    <p v-if="caption" class="px-5 pt-1 pb-8 text-[15px]" data-testid="viewer-caption">
      {{ caption }}
    </p>
  </div>
</template>
