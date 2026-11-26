<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { drafts, setDraft } from '@/lib/drafts'
import ChatIcon from './ChatIcon.vue'

const props = withDefaults(defineProps<{ conversationId: string; maxLength?: number }>(), {
  maxLength: 4000,
})
const emit = defineEmits<{ send: [text: string]; typing: [] }>()

const text = ref(drafts[props.conversationId] ?? '')
const field = ref<HTMLTextAreaElement | null>(null)

const MAX_ROWS = 6
const LINE_PX = 22

const trimmedLength = computed(() => text.value.trim().length)
const tooLong = computed(() => trimmedLength.value > props.maxLength)
const canSend = computed(() => trimmedLength.value > 0 && !tooLong.value)
const showCounter = computed(() => trimmedLength.value >= props.maxLength * 0.85)

/** Das Feld wächst mit dem Text bis zu einer Höchstzahl an Zeilen, danach scrollt es. Der Verlauf darüber bricht nicht um. */
function grow() {
  const el = field.value
  if (!el) return
  el.style.height = 'auto'
  el.style.height = `${Math.min(el.scrollHeight, MAX_ROWS * LINE_PX + 22)}px`
}

function onInput() {
  setDraft(props.conversationId, text.value)
  if (text.value.trim()) emit('typing')
  grow()
}

function submit() {
  if (!canSend.value) return
  emit('send', text.value.trim())
  text.value = ''
  setDraft(props.conversationId, '')
  void nextTick(grow)
}

function onKeydown(event: KeyboardEvent) {
  // Enter sendet, Umschalt+Enter macht eine neue Zeile. Während einer IME-Eingabe (z. B. Japanisch) bestätigt Enter nur den Text.
  if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
    event.preventDefault()
    submit()
  }
}

// Wechselt die Unterhaltung, erscheint deren Entwurf.
watch(
  () => props.conversationId,
  (id) => {
    text.value = drafts[id] ?? ''
    void nextTick(() => {
      grow()
      focusOnLargeScreens()
    })
  },
)

/** Auf kleinen Bildschirmen öffnet ein Fokus sofort die Bildschirmtastatur und verdeckt den Verlauf. */
function focusOnLargeScreens() {
  if (window.matchMedia?.('(min-width: 600px)').matches) field.value?.focus()
}

onMounted(() => {
  grow()
  focusOnLargeScreens()
})

defineExpose({ focus: () => field.value?.focus() })
</script>

<template>
  <form class="border-t border-divider bg-surface px-2 pt-2 pb-3" @submit.prevent="submit">
    <div class="flex items-end gap-1.5">
      <textarea
        ref="field"
        v-model="text"
        rows="1"
        class="max-h-40 min-h-11 flex-1 resize-none rounded-md border border-line bg-app px-3.5 py-[10px] text-[15px] leading-[22px] text-fg outline-none placeholder:text-fg-3 focus:border-select-border focus-visible:ring-2 focus-visible:ring-focus"
        placeholder="Nachricht schreiben"
        aria-label="Nachricht schreiben"
        data-testid="composer"
        :aria-invalid="tooLong"
        @input="onInput"
        @keydown="onKeydown"
      />
      <button
        type="submit"
        class="grid size-11 shrink-0 place-items-center rounded-md transition-colors disabled:cursor-not-allowed"
        :class="
          canSend ? 'bg-primary text-on-primary hover:bg-primary-hover' : 'bg-surface-2 text-fg-3'
        "
        :disabled="!canSend"
        aria-label="Senden"
        data-testid="send"
      >
        <ChatIcon name="send" :size="22" />
      </button>
    </div>
    <div class="mt-1 flex min-h-5 items-center justify-between gap-2 px-1 text-[11px] text-fg-2">
      <span class="hidden medium:inline">Enter sendet · Umschalt+Enter neue Zeile</span>
      <span
        v-if="showCounter"
        class="ml-auto font-semibold"
        :class="tooLong ? 'text-danger-fg' : ''"
        role="status"
        data-testid="counter"
      >
        {{ trimmedLength }} / {{ maxLength }}
      </span>
    </div>
  </form>
</template>
