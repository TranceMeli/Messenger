<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import type { ReplyPreview } from '@weeoo/models'
import { t } from '@/i18n'
import { FILE_ACCEPT, IMAGE_ACCEPT } from '@/lib/attachments'
import { drafts, setDraft } from '@/lib/drafts'
import ChatIcon from './ChatIcon.vue'
import EmojiPicker from './EmojiPicker.vue'

const props = withDefaults(
  defineProps<{
    conversationId: string
    maxLength?: number
    /** Gesetzt: Das Feld bearbeitet eine vorhandene Nachricht statt eine neue zu schreiben. */
    editing?: { seq: number; text: string } | null
    /** Gesetzt: Die nächste Nachricht ist eine Antwort auf diese. */
    replyingTo?: ReplyPreview | null
    /** Meine Nutzer-ID, damit „Antwort an Du“ nicht erscheint. */
    meId?: string
  }>(),
  { maxLength: 4000, editing: null, replyingTo: null, meId: '' },
)
const emit = defineEmits<{
  send: [text: string]
  typing: []
  save: [text: string]
  cancelEdit: []
  cancelReply: []
  attach: [file: File, caption: string]
}>()

// --- Emoji --------------------------------------------------------------------------------------------------
const emojiOpen = ref(false)
const emojiButton = ref<HTMLButtonElement | null>(null)
const emojiPanel = ref<HTMLElement | null>(null)

function closeEmoji(restoreFocus = true) {
  emojiOpen.value = false
  document.removeEventListener('pointerdown', onOutsideEmoji, true)
  if (restoreFocus) field.value?.focus()
}

function onOutsideEmoji(event: Event) {
  const target = event.target as Node
  if (!emojiPanel.value?.contains(target) && !emojiButton.value?.contains(target)) closeEmoji(false)
}

function toggleEmoji() {
  if (emojiOpen.value) return closeEmoji()
  if (attachOpen.value) closeAttach(false)
  emojiOpen.value = true
  document.addEventListener('pointerdown', onOutsideEmoji, true)
}

/** Fügt das Emoji dort ein, wo der Cursor steht, ersetzt eine Auswahl und setzt den Cursor dahinter. */
async function insertEmoji(emoji: string) {
  const el = field.value
  const start = el?.selectionStart ?? text.value.length
  const end = el?.selectionEnd ?? start
  text.value = text.value.slice(0, start) + emoji + text.value.slice(end)
  onInput()
  await nextTick()
  el?.setSelectionRange(start + emoji.length, start + emoji.length)
}

onBeforeUnmount(() => document.removeEventListener('pointerdown', onOutsideEmoji, true))

// --- Dateien anhängen ---------------------------------------------------------------------------------------
const attachOpen = ref(false)
const attachButton = ref<HTMLButtonElement | null>(null)
const attachMenu = ref<HTMLElement | null>(null)
const imageInput = ref<HTMLInputElement | null>(null)
const fileInput = ref<HTMLInputElement | null>(null)

function closeAttach(restoreFocus = true) {
  attachOpen.value = false
  document.removeEventListener('pointerdown', onOutsideAttach, true)
  if (restoreFocus) attachButton.value?.focus()
}

function onOutsideAttach(event: Event) {
  const target = event.target as Node
  if (!attachMenu.value?.contains(target) && !attachButton.value?.contains(target))
    closeAttach(false)
}

async function toggleAttach() {
  if (attachOpen.value) return closeAttach()
  if (emojiOpen.value) closeEmoji(false)
  attachOpen.value = true
  document.addEventListener('pointerdown', onOutsideAttach, true)
  await nextTick()
  attachMenu.value?.querySelector<HTMLElement>('[role="menuitem"]')?.focus()
}

function onAttachKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.stopPropagation()
    closeAttach()
  } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault()
    const items = Array.from(
      attachMenu.value?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? [],
    )
    const index = items.indexOf(document.activeElement as HTMLElement)
    items[(index + (event.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length]?.focus()
  }
}

/** Öffnet die Dateiauswahl des Systems. */
function pick(kind: 'image' | 'file') {
  closeAttach(false)
  ;(kind === 'image' ? imageInput : fileInput).value?.click()
}

/** Die gewählte Datei geht mit dem bisher getippten Text als Beschriftung los. */
function attach(file: File) {
  emit('attach', file, text.value.trim())
  text.value = ''
  setDraft(props.conversationId, '')
  void nextTick(grow)
}

function onFileChosen(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  // Zurücksetzen, damit dieselbe Datei später noch einmal gewählt werden kann.
  input.value = ''
  if (file) attach(file)
}

/** Ein eingefügtes Bild (Strg+V aus der Zwischenablage) wird wie eine gewählte Datei behandelt. */
function onPaste(event: ClipboardEvent) {
  if (props.editing) return
  const file = Array.from(event.clipboardData?.files ?? []).find((f) => f.type.startsWith('image/'))
  if (!file) return
  event.preventDefault()
  attach(file)
}

onBeforeUnmount(() => document.removeEventListener('pointerdown', onOutsideAttach, true))

const text = ref(drafts[props.conversationId] ?? '')
const field = ref<HTMLTextAreaElement | null>(null)

const MAX_ROWS = 6
const LINE_PX = 22

const trimmedLength = computed(() => text.value.trim().length)
const tooLong = computed(() => trimmedLength.value > props.maxLength)
// Beim Bearbeiten gibt es nur etwas zu speichern, wenn sich der Text geändert hat.
const changed = computed(() => !props.editing || text.value.trim() !== props.editing.text.trim())
const canSend = computed(() => trimmedLength.value > 0 && !tooLong.value && changed.value)
const showCounter = computed(() => trimmedLength.value >= props.maxLength * 0.85)

/** Das Feld wächst mit dem Text bis zu einer Höchstzahl an Zeilen, danach scrollt es. Der Verlauf darüber bricht nicht um. */
function grow() {
  const el = field.value
  if (!el) return
  el.style.height = 'auto'
  el.style.height = `${Math.min(el.scrollHeight, MAX_ROWS * LINE_PX + 22)}px`
}

function onInput() {
  // Beim Bearbeiten gehört der Text nicht in den Entwurf der Unterhaltung und löst auch kein „tippt“ aus.
  if (!props.editing) {
    setDraft(props.conversationId, text.value)
    if (text.value.trim()) emit('typing')
  }
  grow()
}

function submit() {
  if (!canSend.value) return
  if (props.editing) {
    emit('save', text.value.trim())
    return
  }
  emit('send', text.value.trim())
  text.value = ''
  setDraft(props.conversationId, '')
  void nextTick(grow)
}

// Beim Bearbeiten wird der Entwurf beiseitegelegt und danach zurückgegeben: Wer mitten im Schreiben eine ältere
// Nachricht korrigiert, verliert seinen Text nicht.
let stashedDraft = ''
watch(
  () => props.editing,
  (now, before) => {
    if (now && !before) {
      stashedDraft = text.value
      text.value = now.text
    } else if (!now && before) {
      text.value = stashedDraft
      stashedDraft = ''
    } else if (now && before && now.seq !== before.seq) {
      text.value = now.text
    }
    void nextTick(() => {
      grow()
      field.value?.focus()
    })
  },
)

function onKeydown(event: KeyboardEvent) {
  // Enter sendet, Umschalt+Enter macht eine neue Zeile. Während einer IME-Eingabe (z. B. Japanisch) bestätigt Enter nur den Text.
  if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
    event.preventDefault()
    submit()
  }
  if (event.key === 'Escape' && props.editing) {
    event.preventDefault()
    emit('cancelEdit')
  } else if (event.key === 'Escape' && props.replyingTo) {
    event.preventDefault()
    emit('cancelReply')
  }
}

// Wer auf „Antworten“ tippt, will sofort schreiben: Der Fokus geht ins Feld.
watch(
  () => props.replyingTo,
  (now) => {
    if (now) void nextTick(() => field.value?.focus())
  },
)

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

defineExpose({ focus: () => field.value?.focus(), pick })
</script>

<template>
  <form class="border-t border-divider bg-surface px-2 pt-2 pb-3" @submit.prevent="submit">
    <div
      v-if="replyingTo && !editing"
      class="mb-2 flex items-center gap-2.5 border-b border-divider px-1 pb-2"
      data-testid="reply-bar"
    >
      <ChatIcon name="reply" :size="20" class="shrink-0 text-primary-soft-fg" />
      <div class="min-w-0 flex-1 border-l-[3px] border-primary pl-2">
        <p class="text-xs font-bold">
          {{
            t('composer.replyTo', {
              name: replyingTo.senderId === meId ? t('composer.yourself') : replyingTo.senderName,
            })
          }}
        </p>
        <p class="truncate text-[13px] text-fg-2">{{ replyingTo.text }}</p>
      </div>
      <button
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md text-fg-2 hover:bg-surface-2"
        :aria-label="t('composer.cancelReply')"
        data-testid="cancel-reply"
        @click="emit('cancelReply')"
      >
        <ChatIcon name="close" :size="22" />
      </button>
    </div>
    <div
      v-if="editing"
      class="mb-2 flex items-center gap-2.5 border-b border-divider px-1 pb-2"
      data-testid="edit-bar"
    >
      <ChatIcon name="edit" :size="20" class="shrink-0 text-primary-soft-fg" />
      <div class="min-w-0 flex-1 border-l-[3px] border-primary pl-2">
        <p class="text-xs font-bold">{{ t('composer.editMessage') }}</p>
        <p class="truncate text-[13px] text-fg-2">{{ editing.text }}</p>
      </div>
      <button
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md text-fg-2 hover:bg-surface-2"
        :aria-label="t('composer.cancelEdit')"
        data-testid="cancel-edit"
        @click="emit('cancelEdit')"
      >
        <ChatIcon name="close" :size="22" />
      </button>
    </div>
    <div class="relative flex items-end gap-1.5">
      <!-- Anhängen: zwei Wege, damit die Auswahl auf dem Handy bei „Foto“ die Galerie öffnet. -->
      <template v-if="!editing">
        <button
          ref="attachButton"
          type="button"
          class="grid size-11 shrink-0 place-items-center rounded-md text-fg-2 hover:bg-surface-2"
          :class="attachOpen ? 'bg-surface-2' : ''"
          aria-haspopup="menu"
          :aria-expanded="attachOpen"
          :aria-label="t('composer.attach')"
          data-testid="attach"
          @click="toggleAttach"
        >
          <ChatIcon name="clip" :size="24" />
        </button>
        <div
          v-if="attachOpen"
          ref="attachMenu"
          role="menu"
          :aria-label="t('composer.attachMenu')"
          class="absolute bottom-full left-0 z-20 mb-2 w-72 rounded-lg border border-line bg-elevated p-1.5 shadow-lg"
          @keydown="onAttachKeydown"
        >
          <button
            type="button"
            role="menuitem"
            class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
            data-testid="attach-image"
            @click="pick('image')"
          >
            <ChatIcon name="image" :size="20" />
            {{ t('composer.pickPhoto') }}
          </button>
          <button
            type="button"
            role="menuitem"
            class="flex min-h-11 w-full items-center gap-2.5 rounded-md px-3 text-left text-sm font-medium hover:bg-surface-2 focus-visible:bg-surface-2"
            data-testid="attach-file"
            @click="pick('file')"
          >
            <ChatIcon name="file" :size="20" />
            {{ t('composer.pickFile') }}
          </button>
          <p class="px-3 pt-1.5 pb-1 text-xs text-fg-2">
            {{ t('composer.attachHint') }}
          </p>
        </div>
        <input
          ref="imageInput"
          type="file"
          class="hidden"
          :accept="IMAGE_ACCEPT"
          tabindex="-1"
          aria-hidden="true"
          data-testid="image-input"
          @change="onFileChosen"
        />
        <input
          ref="fileInput"
          type="file"
          class="hidden"
          :accept="FILE_ACCEPT"
          tabindex="-1"
          aria-hidden="true"
          data-testid="file-input"
          @change="onFileChosen"
        />
      </template>
      <button
        ref="emojiButton"
        type="button"
        class="grid size-11 shrink-0 place-items-center rounded-md text-fg-2 hover:bg-surface-2"
        :class="emojiOpen ? 'bg-surface-2' : ''"
        aria-haspopup="dialog"
        :aria-expanded="emojiOpen"
        :aria-label="t('composer.emoji')"
        data-testid="emoji"
        @click="toggleEmoji"
      >
        <ChatIcon name="smile" :size="24" />
      </button>
      <div v-if="emojiOpen" ref="emojiPanel" class="absolute bottom-full left-0 z-20 mb-2">
        <EmojiPicker @pick="insertEmoji" @close="closeEmoji()" />
      </div>
      <textarea
        ref="field"
        v-model="text"
        rows="1"
        class="max-h-40 min-h-11 flex-1 resize-none rounded-md border border-line bg-app px-3.5 py-[10px] text-[15px] leading-[22px] text-fg outline-none placeholder:text-fg-3 focus:border-select-border focus-visible:ring-2 focus-visible:ring-focus"
        :placeholder="t('composer.write')"
        :aria-label="t('composer.write')"
        data-testid="composer"
        :aria-invalid="tooLong"
        @input="onInput"
        @keydown="onKeydown"
        @paste="onPaste"
      />
      <button
        type="submit"
        class="grid size-11 shrink-0 place-items-center rounded-md transition-colors disabled:cursor-not-allowed"
        :class="
          canSend ? 'bg-primary text-on-primary hover:bg-primary-hover' : 'bg-surface-2 text-fg-3'
        "
        :disabled="!canSend"
        :aria-label="editing ? t('composer.saveEdit') : t('composer.send')"
        data-testid="send"
      >
        <ChatIcon :name="editing ? 'check' : 'send'" :size="22" />
      </button>
    </div>
    <div class="mt-1 flex min-h-5 items-center justify-between gap-2 px-1 text-[11px] text-fg-2">
      <span class="hidden medium:inline">{{
        editing ? t('composer.keysEdit') : t('composer.keysSend')
      }}</span>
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
