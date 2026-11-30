<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import type { ConversationSummary, GroupDetail } from '@weeoo/models'
import { WAvatar, WButton } from '@weeoo/ui'
import { t } from '@/i18n'
import { roleName } from '@/lib/roles'
import { topicStyle } from '@/lib/topics'
import { api } from '@/services/api'
import { useChatStore } from '@/stores/chat'
import ChatIcon from './ChatIcon.vue'

const props = defineProps<{ conversation: ConversationSummary }>()
const chat = useChatStore()

const group = ref<GroupDetail | null>(null)

async function load() {
  group.value = null
  if (!props.conversation.groupId) return
  try {
    group.value = await api.groups.detail(props.conversation.groupId)
  } catch {
    // Das Panel ist eine Zugabe. Ohne Daten bleibt der Link zur Gruppenseite.
  }
}

onMounted(load)
watch(() => props.conversation.groupId, load)
// Ändern sich die Mitglieder, soll das Panel mitziehen.
watch(
  () => chat.conversations.length,
  () => void load(),
)
</script>

<template>
  <aside
    class="flex w-[300px] shrink-0 flex-col gap-4 overflow-y-auto border-l border-divider bg-surface p-5"
    :aria-label="t('info.label')"
    data-testid="info-panel"
  >
    <div class="flex flex-col items-center text-center">
      <WAvatar
        :name="conversation.title"
        shape="rounded"
        :size="72"
        :background="topicStyle(conversation.topic ?? 'General').background"
        :foreground="topicStyle(conversation.topic ?? 'General').foreground"
      />
      <h2 class="mt-2 text-lg font-bold">{{ conversation.title }}</h2>
      <p v-if="group" class="text-sm text-fg-2">
        {{
          t('info.memberLine', { count: group.memberCount, topic: topicStyle(group.topic).label })
        }}
      </p>
    </div>

    <section v-if="group" :aria-label="t('info.members')">
      <h3 class="mb-1 text-xs font-bold tracking-wide text-fg-2 uppercase">
        {{ t('info.members') }}
      </h3>
      <ul>
        <li
          v-for="m in group.members.slice(0, 5)"
          :key="m.userId"
          class="flex min-h-12 items-center gap-3"
        >
          <WAvatar :name="m.displayName" :size="36" />
          <span class="min-w-0 flex-1">
            <span class="block truncate font-semibold"
              >{{ m.displayName }}{{ m.isMe ? t('info.you') : '' }}</span
            >
            <span class="block text-xs text-fg-2">{{ roleName(m.role) }}</span>
          </span>
        </li>
      </ul>
      <p v-if="group.members.length > 5" class="mt-1 text-sm text-fg-2">
        {{ t('info.more', { count: group.members.length - 5 }) }}
      </p>
    </section>

    <div class="mt-auto flex flex-col gap-2">
      <RouterLink
        v-if="conversation.groupId"
        :to="`/groups/${conversation.groupId}`"
        class="inline-flex min-h-11 items-center justify-center rounded-md border border-line px-4 text-sm font-semibold hover:bg-surface-2"
      >
        {{ t('info.details') }}
      </RouterLink>
      <WButton
        variant="secondary"
        :aria-pressed="conversation.isMuted"
        data-testid="panel-mute"
        @click="chat.setMuted(conversation.id, !conversation.isMuted)"
      >
        <ChatIcon name="bellOff" :size="18" />
        {{ conversation.isMuted ? t('menu.unmute') : t('menu.mute') }}
      </WButton>
    </div>
  </aside>
</template>
