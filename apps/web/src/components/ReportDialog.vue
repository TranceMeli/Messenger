<script setup lang="ts">
import { ref, watch } from 'vue'
import type { ReportReason } from '@weeoo/models'
import { WAlert, WButton, WDialog, WTextarea } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { reportReasons } from '@/lib/reportReasons'
import { api } from '@/services/api'

/** Die gemeldete Nachricht. Ohne sie wird die Person gemeldet. */
export interface ReportedMessage {
  conversationId: string
  seq: number
  text: string
  /** Name der Gruppe, deren Moderation zuständig ist, wenn die Nachricht aus einer privaten Unterhaltung stammt. */
  privateVia: string | null
}

const props = defineProps<{
  open: boolean
  name: string
  groupId?: string
  userId?: string
  message?: ReportedMessage
}>()
const emit = defineEmits<{ close: []; reported: [] }>()

const reasons = reportReasons

const reason = ref<ReportReason | null>(null)
const details = ref('')
const error = ref<string | null>(null)
const reasonError = ref<string | null>(null)
const sending = ref(false)

// Wer einen Grund wählt, hat den Hinweis „Bitte wähle einen Grund aus“ erledigt.
watch(reason, (value) => {
  if (value) reasonError.value = null
})

// Jede neue Meldung beginnt leer, auch wenn der Dialog vorher abgebrochen wurde.
watch(
  () => props.open,
  (open) => {
    if (!open) return
    reason.value = null
    details.value = ''
    error.value = null
    reasonError.value = null
  },
)

async function send() {
  error.value = null
  if (!reason.value) {
    reasonError.value = 'Bitte wähle einen Grund aus.'
    return
  }
  reasonError.value = null
  sending.value = true
  try {
    const text = details.value.trim() || null
    if (props.message) {
      await api.chat.reportMessage(
        props.message.conversationId,
        props.message.seq,
        reason.value,
        text,
      )
    } else {
      await api.groups.report(props.groupId!, props.userId!, reason.value, text)
    }
    emit('reported')
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    sending.value = false
  }
}
</script>

<template>
  <WDialog
    :open="open"
    :title="message ? `Nachricht von ${name} melden` : `${name} melden`"
    @close="emit('close')"
  >
    <blockquote
      v-if="message"
      class="mb-3 rounded-md border-l-4 border-primary bg-surface-2 px-3 py-2"
      data-testid="report-quote"
    >
      <p class="text-xs font-bold text-fg">{{ name }}</p>
      <p class="max-h-24 overflow-y-auto text-sm break-words whitespace-pre-wrap text-fg-2">
        {{ message.text }}
      </p>
    </blockquote>

    <p v-if="message?.privateVia" class="mb-4" data-testid="report-private-note">
      Das ist eine private Nachricht. Die Moderatoren der gemeinsamen Gruppe „{{
        message.privateVia
      }}“ sehen nur diese Nachricht, nicht euren ganzen Chat. {{ name }} erfährt nicht, dass sie von
      dir kommt.
    </p>
    <p v-else class="mb-4">
      Deine Meldung sehen nur die Moderatoren dieser Gruppe. {{ name }} erfährt nicht, dass sie von
      dir kommt.
    </p>

    <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>

    <fieldset class="mb-4" :aria-describedby="reasonError ? 'report-reason-error' : undefined">
      <legend class="mb-2 text-sm font-semibold text-fg">Was ist passiert?</legend>
      <div class="flex flex-col gap-1">
        <label
          v-for="option in reasons"
          :key="option.value"
          class="flex min-h-11 cursor-pointer items-center gap-3 rounded-md px-2 hover:bg-surface-2"
        >
          <input
            v-model="reason"
            type="radio"
            name="report-reason"
            :value="option.value"
            class="size-5"
          />
          <span class="text-fg">{{ option.label }}</span>
        </label>
      </div>
      <p
        v-if="reasonError"
        id="report-reason-error"
        class="mt-1 text-sm text-danger-fg"
        role="alert"
      >
        {{ reasonError }}
      </p>
    </fieldset>

    <WTextarea
      v-model="details"
      label="Möchtest du etwas ergänzen? (freiwillig)"
      :maxlength="500"
      :rows="3"
    />

    <template #actions>
      <WButton
        variant="secondary"
        data-autofocus
        data-testid="report-cancel"
        @click="emit('close')"
      >
        Abbrechen
      </WButton>
      <WButton :loading="sending" data-testid="report-send" @click="send">Meldung senden</WButton>
    </template>
  </WDialog>
</template>
