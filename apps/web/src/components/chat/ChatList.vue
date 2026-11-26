<script setup lang="ts">
import { computed, ref } from 'vue'
import { WAlert, WButton } from '@weeoo/ui'
import { drafts } from '@/lib/drafts'
import { useChatStore } from '@/stores/chat'
import ConversationRow from './ConversationRow.vue'

const chat = useChatStore()

type Filter = 'all' | 'unread' | 'groups' | 'direct'
const filter = ref<Filter>('all')

const unreadChats = computed(() => chat.conversations.filter((c) => c.unreadCount > 0).length)

const filters = computed(() => [
  { id: 'all' as const, label: 'Alle', count: 0 },
  { id: 'unread' as const, label: 'Ungelesen', count: unreadChats.value },
  { id: 'groups' as const, label: 'Gruppen', count: 0 },
  { id: 'direct' as const, label: 'Privat', count: 0 },
])

const visible = computed(() =>
  chat.conversations.filter((c) => {
    if (filter.value === 'unread') return c.unreadCount > 0
    if (filter.value === 'groups') return c.type === 'Group'
    if (filter.value === 'direct') return c.type === 'Direct'
    return true
  }),
)

const emptyText = computed(
  () =>
    ({
      all: 'Du hast noch keine Unterhaltung. Sobald dich das Matching einer Gruppe zuordnet, erscheint sie hier.',
      unread: 'Alles gelesen.',
      groups: 'Du bist in keiner Gruppe.',
      direct:
        'Du hast noch keine privaten Unterhaltungen. Schreibe jemandem aus deiner Gruppe über die Mitgliederliste.',
    })[filter.value],
)

function typingIn(id: string): string[] {
  return Object.values(chat.threads[id]?.typing ?? {})
}
</script>

<template>
  <section class="flex min-h-0 flex-1 flex-col" aria-label="Chat-Liste">
    <div class="flex gap-2 overflow-x-auto px-4 pb-3" role="group" aria-label="Filter">
      <button
        v-for="f in filters"
        :key="f.id"
        type="button"
        class="inline-flex min-h-11 shrink-0 items-center gap-1.5 rounded-full px-4 text-sm"
        :class="
          filter === f.id
            ? 'bg-fg font-semibold text-surface'
            : 'bg-surface-2 font-medium text-fg hover:bg-surface-3'
        "
        :aria-pressed="filter === f.id"
        :data-testid="`filter-${f.id}`"
        @click="filter = f.id"
      >
        {{ f.label }}
        <span
          v-if="f.count > 0"
          class="grid h-5 min-w-5 place-items-center rounded-full bg-primary px-1 text-xs font-bold text-on-primary"
        >
          {{ f.count }}
        </span>
      </button>
    </div>

    <!-- Laden: Skelett statt eines Sprungs. -->
    <ul
      v-if="!chat.listLoaded && !chat.listError"
      class="flex flex-col gap-2 px-4"
      role="status"
      aria-label="Chats werden geladen"
    >
      <li v-for="i in 5" :key="i" class="flex items-center gap-3 py-2">
        <div class="size-[52px] animate-pulse rounded-lg bg-surface-3" />
        <div class="flex-1 space-y-2">
          <div class="h-3.5 w-1/2 animate-pulse rounded bg-surface-3" />
          <div class="h-3 w-3/4 animate-pulse rounded bg-surface-3" />
        </div>
      </li>
    </ul>

    <div v-else-if="chat.listError && !chat.listLoaded" class="px-4">
      <WAlert>{{ chat.listError }}</WAlert>
      <WButton class="mt-3" variant="secondary" data-testid="reload-list" @click="chat.loadList()"
        >Erneut versuchen</WButton
      >
    </div>

    <p v-else-if="visible.length === 0" class="px-4 py-6 text-fg-2" data-testid="empty-list">
      {{ emptyText }}
    </p>

    <nav v-else class="min-h-0 flex-1 overflow-y-auto" aria-label="Unterhaltungen">
      <ConversationRow
        v-for="c in visible"
        :key="c.id"
        :conversation="c"
        :active="c.id === chat.openId"
        :draft="drafts[c.id]"
        :typing="typingIn(c.id)"
      />
    </nav>
  </section>
</template>
