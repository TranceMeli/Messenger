<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { t } from '@/i18n'
import type { Attachment } from '@weeoo/models'
import { WButton } from '@weeoo/ui'
import { formatBytes, typeLabel } from '@/lib/attachments'
import { toFormError } from '@/lib/errors'
import { downloadAttachment, loadAttachmentUrl } from '@/lib/mediaCache'
import ChatIcon from './ChatIcon.vue'

/**
 * Die Datei einer Nachricht. Bilder erscheinen als Vorschau (ein Tipp öffnet die Bildansicht), alles andere als Zeile mit
 * Name, Größe und Herunterladen. Die Dateien liegen hinter der Anmeldung und werden darum mit Token geladen. Der Platz
 * für ein Bild ist von Anfang an reserviert, damit der Verlauf beim Laden nicht springt.
 */
const props = defineProps<{ conversationId: string; seq: number; attachment: Attachment }>()
const emit = defineEmits<{ open: [seq: number] }>()

const MAX_WIDTH = 240
const MAX_HEIGHT = 320

const url = ref<string | null>(null)
const failed = ref(false)
const downloading = ref(false)
const downloadError = ref<string | null>(null)

/** Die Größe der Vorschau: so groß wie das Bild, aber in einen Rahmen eingepasst. */
const box = computed(() => {
  const { width, height } = props.attachment
  if (!width || !height) return { width: MAX_WIDTH, height: MAX_WIDTH * 0.75 }
  const scale = Math.min(MAX_WIDTH / width, MAX_HEIGHT / height, 1)
  return {
    width: Math.max(80, Math.round(width * scale)),
    height: Math.max(60, Math.round(height * scale)),
  }
})

async function loadImage() {
  failed.value = false
  url.value = null
  try {
    url.value = await loadAttachmentUrl(
      props.conversationId,
      props.seq,
      props.attachment.hasThumbnail,
    )
  } catch {
    failed.value = true
  }
}

async function download() {
  downloading.value = true
  downloadError.value = null
  try {
    await downloadAttachment(props.conversationId, props.seq, props.attachment.fileName)
  } catch (e) {
    downloadError.value = toFormError(e).message
  } finally {
    downloading.value = false
  }
}

onMounted(() => {
  if (props.attachment.kind === 'Image') void loadImage()
})
watch(
  () => [props.conversationId, props.seq],
  () => {
    if (props.attachment.kind === 'Image') void loadImage()
  },
)
</script>

<template>
  <div v-if="attachment.kind === 'Image'" class="mb-1.5" data-testid="attachment-image">
    <button
      v-if="url"
      type="button"
      class="block overflow-hidden rounded-lg focus-visible:ring-2 focus-visible:ring-focus"
      :style="{ width: `${box.width}px`, height: `${box.height}px` }"
      :aria-label="t('attach.open', { name: attachment.fileName })"
      data-testid="attachment-open"
      @click="emit('open', seq)"
    >
      <img :src="url" :alt="attachment.fileName" class="size-full object-cover" draggable="false" />
    </button>
    <div
      v-else-if="failed"
      class="flex flex-col items-start justify-center gap-1.5 rounded-lg border border-dashed border-line p-3 text-sm text-fg-2"
      :style="{ width: `${box.width}px`, minHeight: `${box.height}px` }"
      role="alert"
      data-testid="attachment-failed"
    >
      <span class="flex items-center gap-1.5"
        ><ChatIcon name="alert" :size="16" />{{ t('attach.failed') }}</span
      >
      <WButton variant="secondary" data-testid="attachment-retry" @click="loadImage">{{
        t('attach.reload')
      }}</WButton>
    </div>
    <div
      v-else
      class="animate-pulse rounded-lg bg-surface-3"
      :style="{ width: `${box.width}px`, height: `${box.height}px` }"
      role="status"
      :aria-label="t('attach.loading', { name: attachment.fileName })"
      data-testid="attachment-loading"
    />
  </div>

  <div v-else class="mb-1.5 min-w-[200px]" data-testid="attachment-file">
    <div class="flex items-center gap-2.5">
      <div class="grid size-10 shrink-0 place-items-center rounded-md bg-black/5 text-fg">
        <ChatIcon name="file" :size="22" />
      </div>
      <div class="min-w-0 flex-1">
        <p class="truncate text-sm font-semibold" :title="attachment.fileName">
          {{ attachment.fileName }}
        </p>
        <p class="text-xs text-fg-2">
          {{ formatBytes(attachment.sizeBytes) }} ·
          {{ typeLabel(attachment.contentType, attachment.fileName) }}
        </p>
      </div>
      <button
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-black/10 focus-visible:ring-2 focus-visible:ring-focus disabled:opacity-50"
        :disabled="downloading"
        :aria-label="t('attach.download', { name: attachment.fileName })"
        data-testid="attachment-download"
        @click="download"
      >
        <ChatIcon name="download" :size="20" />
      </button>
    </div>
    <p
      v-if="downloadError"
      class="mt-1 text-xs text-danger-fg"
      role="alert"
      data-testid="download-error"
    >
      {{ downloadError }}
    </p>
  </div>
</template>
