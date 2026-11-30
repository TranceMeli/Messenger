<script setup lang="ts">
import { computed, ref } from 'vue'
import { t } from '@/i18n'
import { WButton } from '@weeoo/ui'
import { formatBytes } from '@/lib/attachments'
import { formatClock, type LocalMessage } from '@/lib/chatFormat'
import ChatIcon from './ChatIcon.vue'
import MessageStatus from './MessageStatus.vue'
import ReplyQuote from './ReplyQuote.vue'

const props = defineProps<{ message: LocalMessage }>()
const emit = defineEmits<{ retry: []; discard: []; cancel: []; replace: [] }>()

// Hat die Datei die Endung eines Bildes, ist aber keins, lässt sich die Vorschau nicht darstellen. Dann zeigt die Zeile
// mit Dateiname und Größe, worum es geht.
const previewBroken = ref(false)
const showPreview = computed(() => !!props.message.attachment?.previewUrl && !previewBroken.value)
</script>

<template>
  <div class="flex flex-col items-end" :data-testid="`local-${message.state}`">
    <div
      class="max-w-[80%] rounded-[16px_16px_4px_16px] bg-primary-soft px-3 py-2 text-primary-soft-fg"
      :class="message.state === 'failed' ? 'border-2 border-danger' : ''"
    >
      <ReplyQuote v-if="message.replyTo" :reply="message.replyTo" />

      <!-- Eine Datei, die noch hochgeladen wird oder nicht ankam: Vorschau bzw. Dateizeile, mit Fortschritt. -->
      <div v-if="message.attachment" class="mb-1.5 min-w-[200px]" data-testid="local-attachment">
        <img
          v-if="showPreview"
          :src="message.attachment.previewUrl"
          :alt="message.attachment.name"
          class="mb-1.5 max-h-60 max-w-60 rounded-lg object-cover"
          :class="message.state === 'pending' ? 'opacity-70' : ''"
          data-testid="local-preview"
          @error="previewBroken = true"
        />
        <div v-if="!showPreview || message.state === 'pending'" class="flex items-center gap-2.5">
          <div class="grid size-10 shrink-0 place-items-center rounded-md bg-black/5">
            <ChatIcon name="file" :size="22" />
          </div>
          <div class="min-w-0 flex-1">
            <p class="truncate text-sm font-semibold">{{ message.attachment.name }}</p>
            <p class="text-xs text-fg-2">{{ formatBytes(message.attachment.size) }}</p>
          </div>
          <button
            v-if="message.state === 'pending'"
            type="button"
            class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-black/10 focus-visible:ring-2 focus-visible:ring-focus"
            :aria-label="t('local.cancelUpload')"
            data-testid="cancel-upload"
            @click="emit('cancel')"
          >
            <ChatIcon name="close" :size="20" />
          </button>
        </div>
        <div
          v-if="message.state === 'pending'"
          class="mt-1.5"
          role="progressbar"
          :aria-label="t('local.upload')"
          :aria-valuenow="message.progress ?? 0"
          aria-valuemin="0"
          aria-valuemax="100"
          data-testid="upload-progress"
        >
          <div class="h-1.5 rounded-full bg-black/10">
            <div
              class="h-1.5 rounded-full bg-primary transition-[width]"
              :style="{ width: `${message.progress ?? 0}%` }"
            />
          </div>
          <p class="mt-0.5 text-[11px] text-fg-2">
            {{ t('local.uploading', { progress: message.progress ?? 0 }) }}
          </p>
        </div>
      </div>

      <p v-if="message.body" class="text-[15px] leading-snug break-words whitespace-pre-wrap">
        {{ message.body }}
      </p>
      <div class="mt-0.5 flex items-center justify-end gap-1.5 text-[11px]">
        <time>{{ formatClock(message.createdAt) }}</time>
        <MessageStatus v-if="message.state === 'pending' && !message.attachment" status="Pending" />
        <span
          v-else-if="message.state === 'failed'"
          class="inline-flex items-center gap-1 font-semibold text-danger-fg"
        >
          <ChatIcon name="alert" :size="14" :label="t('local.notSent')" />
          {{ t('local.notSent') }}
        </span>
      </div>
    </div>
    <!-- Fehler erklären und eine nächste Aktion anbieten. Wo ein neuer Versuch nichts ändert, wird nur eine andere Datei angeboten. -->
    <div
      v-if="message.state === 'failed'"
      class="mt-1 flex flex-wrap items-center justify-end gap-2"
      role="alert"
    >
      <span class="text-xs text-fg-2" data-testid="local-error">{{ message.error }}</span>
      <template v-if="message.file && message.retryable === false">
        <WButton variant="secondary" data-testid="replace" @click="emit('replace')">{{
          t('local.pickOther')
        }}</WButton>
      </template>
      <WButton v-else variant="secondary" data-testid="retry" @click="emit('retry')">{{
        t('local.resend')
      }}</WButton>
      <WButton variant="ghost" data-testid="discard" @click="emit('discard')">{{
        t('local.discard')
      }}</WButton>
    </div>
  </div>
</template>
