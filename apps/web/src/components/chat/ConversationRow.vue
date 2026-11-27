<script setup lang="ts">
import { computed, ref } from 'vue'
import { RouterLink } from 'vue-router'
import type { ConversationSummary } from '@weeoo/models'
import { WAvatar } from '@weeoo/ui'
import { formatListTime, previewOf } from '@/lib/chatFormat'
import { topicStyle } from '@/lib/topics'
import ChatIcon from './ChatIcon.vue'
import ConversationMenu from './ConversationMenu.vue'
import MessageStatus from './MessageStatus.vue'

const props = defineProps<{
  conversation: ConversationSummary
  active: boolean
  draft?: string
  /** Wer gerade in dieser Unterhaltung tippt. */
  typing?: string[]
}>()

const menu = ref<InstanceType<typeof ConversationMenu> | null>(null)

const topic = computed(() => topicStyle(props.conversation.topic ?? 'General'))
const isGroup = computed(() => props.conversation.type === 'Group')
const unread = computed(() => props.conversation.unreadCount)
const last = computed(() => props.conversation.lastMessage)

const preview = computed(() => {
  if (last.value?.senderBlockedByMe) return 'Nachricht einer blockierten Person'
  if (!last.value) return 'Noch keine Nachrichten'
  // Eine Datei erscheint als „Foto“ oder „Datei“, mit Text dahinter, wenn es einen gibt.
  const fileLabel = last.value.attachmentKind === 'Image' ? 'Foto' : 'Datei'
  const text = last.value.isDeleted
    ? last.value.deletedByModeration
      ? 'Nachricht von der Moderation gelöscht'
      : 'Nachricht gelöscht'
    : last.value.attachmentKind
      ? last.value.body
        ? `${fileLabel}: ${previewOf(last.value.body)}`
        : fileLabel
      : previewOf(last.value.body)
  if (last.value.isMine) return `Du: ${text}`
  return isGroup.value ? `${last.value.senderName}: ${text}` : text
})

const label = computed(() => {
  const parts = [props.conversation.title]
  if (unread.value > 0) parts.push(`${unread.value} ungelesen`)
  if (props.conversation.isMuted) parts.push('stummgeschaltet')
  if (props.conversation.isQuiet) parts.push('ruhig')
  return parts.join(', ')
})
</script>

<template>
  <!-- Rechtsklick öffnet das Menü. Der Knopf rechts erscheint beim Hover oder Fokus. Auf Touch-Geräten gibt es das Menü im Chat-Kopf. -->
  <div class="group relative" @contextmenu.prevent="menu?.openMenu()">
    <RouterLink
      :to="`/chat/${conversation.id}`"
      class="flex min-h-[68px] items-center gap-3 border-l-4 px-4 py-2.5 transition-colors hover:bg-surface-2 focus-visible:ring-2 focus-visible:ring-focus focus-visible:outline-none"
      :class="active ? 'border-primary bg-primary-soft' : 'border-transparent'"
      :aria-current="active ? 'page' : undefined"
      :aria-label="label"
      :data-testid="`conversation-${conversation.id}`"
    >
      <WAvatar
        :name="conversation.title"
        :shape="isGroup ? 'rounded' : 'circle'"
        :size="52"
        :background="isGroup ? topic.background : undefined"
        :foreground="isGroup ? topic.foreground : undefined"
      />
      <div class="min-w-0 flex-1">
        <div class="flex items-center justify-between gap-2">
          <span class="flex min-w-0 items-center gap-1.5">
            <span class="truncate text-base" :class="unread > 0 ? 'font-bold' : 'font-semibold'">{{
              conversation.title
            }}</span>
            <span
              v-if="conversation.isQuiet"
              class="inline-flex h-[18px] shrink-0 items-center gap-1 rounded-full bg-surface-2 px-2 text-[11px] font-semibold text-fg-2"
              data-testid="quiet"
            >
              <ChatIcon name="moon" :size="11" />
              Ruhig
            </span>
          </span>
          <time
            v-if="last"
            class="shrink-0 text-xs [@media(hover:hover)]:group-focus-within:invisible [@media(hover:hover)]:group-hover:invisible"
            :class="unread > 0 ? 'font-semibold text-fg' : 'text-fg-2'"
          >
            {{ formatListTime(last.createdAt) }}
          </time>
        </div>
        <div class="mt-0.5 flex items-center justify-between gap-2">
          <span
            class="flex min-w-0 items-center gap-1 text-sm"
            :class="unread > 0 ? 'font-semibold text-fg' : 'text-fg-2'"
          >
            <span
              v-if="typing && typing.length > 0"
              class="truncate font-semibold text-primary-soft-fg"
              data-testid="row-typing"
            >
              {{ typing[0] }} schreibt …
            </span>
            <template v-else-if="draft">
              <span class="shrink-0 font-semibold text-danger-fg" data-testid="draft"
                >Entwurf:</span
              >
              <span class="truncate">{{ previewOf(draft) }}</span>
            </template>
            <template v-else>
              <MessageStatus
                v-if="last?.isMine && last.status"
                :status="last.status"
                class="shrink-0"
              />
              <span class="truncate">{{ preview }}</span>
            </template>
          </span>
          <span class="flex shrink-0 items-center gap-1.5">
            <ChatIcon
              v-if="conversation.isMuted"
              name="bellOff"
              :size="16"
              label="Stummgeschaltet"
              class="text-fg-2"
            />
            <span
              v-if="unread > 0"
              class="grid h-[22px] min-w-[22px] place-items-center rounded-full px-1.5 text-xs font-bold"
              :class="conversation.isMuted ? 'bg-fg-2 text-surface' : 'bg-primary text-on-primary'"
              data-testid="unread-badge"
            >
              {{ unread }}
            </span>
          </span>
        </div>
      </div>
    </RouterLink>
    <ConversationMenu
      ref="menu"
      :conversation="conversation"
      class="absolute top-2 right-2 hidden [@media(hover:hover)]:block"
    />
  </div>
</template>
