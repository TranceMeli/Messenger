<script setup lang="ts">
import { computed, ref } from 'vue'
import type { ConversationSummary } from '@weeoo/models'
import { WAlert, WButton, WToast } from '@weeoo/ui'
import { t } from '@/i18n'
import { drafts } from '@/lib/drafts'
import { useChatStore } from '@/stores/chat'
import ChatIcon from './ChatIcon.vue'
import ChatSearch from './ChatSearch.vue'
import ConversationRow from './ConversationRow.vue'

const chat = useChatStore()

type Filter = 'all' | 'unread' | 'groups' | 'direct'
const filter = ref<Filter>('all')
/** Die Archivansicht ersetzt die Liste. Ein Tipp auf den Eintrag unten öffnet sie, „Zurück“ schließt sie. */
const archiveOpen = ref(false)

// --- Suche ----------------------------------------------------------------------------------------------------
// Solange die Suche etwas anzeigt, verdrängt sie die Liste. Die Filter „Gruppen“ und „Privat“ gelten auch für sie.
const searchRef = ref<InstanceType<typeof ChatSearch> | null>(null)
const searchActive = ref(false)
const searchScope = computed(() =>
  filter.value === 'groups' ? 'groups' : filter.value === 'direct' ? 'direct' : 'all',
)
defineExpose({ focusSearch: () => searchRef.value?.focus() })

const unreadChats = computed(
  () => chat.conversations.filter((c) => !c.isArchived && c.unreadCount > 0).length,
)

const filters = computed(() => [
  { id: 'all' as const, label: t('chatList.filterAll'), count: 0 },
  { id: 'unread' as const, label: t('chatList.filterUnread'), count: unreadChats.value },
  { id: 'groups' as const, label: t('chatList.filterGroups'), count: 0 },
  { id: 'direct' as const, label: t('chatList.filterDirect'), count: 0 },
])

function matches(c: ConversationSummary) {
  if (filter.value === 'unread') return c.unreadCount > 0
  if (filter.value === 'groups') return c.type === 'Group'
  if (filter.value === 'direct') return c.type === 'Direct'
  return true
}

const pinnedVisible = computed(() => chat.pinned.filter(matches))
const regularVisible = computed(() => chat.regular.filter(matches))
const visibleCount = computed(() => pinnedVisible.value.length + regularVisible.value.length)
const archivedCount = computed(() => chat.archived.length)

const emptyText = computed(
  () =>
    ({
      all: t('chatList.emptyAll'),
      unread: t('chatList.emptyUnread'),
      groups: t('chatList.emptyGroups'),
      direct: t('chatList.emptyDirect'),
    })[filter.value],
)

function typingIn(id: string): string[] {
  return Object.values(chat.threads[id]?.typing ?? {})
}

// --- Rückmeldung zu Aktionen ----------------------------------------------------------------------------------
// Meldung und Fehler liegen im Store (siehe dort), die Zeilen selbst verschwinden ja schon beim Archivieren.
const notice = computed(() => chat.listNotice)
const actionError = computed(() => chat.listActionError)

function undo() {
  chat.listNotice?.undo?.()
  chat.dismissListNotice()
}
</script>

<template>
  <section class="flex min-h-0 flex-1 flex-col" :aria-label="t('chatList.label')">
    <!-- Archivansicht -->
    <template v-if="archiveOpen">
      <div class="flex items-center gap-1 px-2 pb-2">
        <button
          type="button"
          class="grid size-11 shrink-0 place-items-center rounded-md hover:bg-surface-2"
          :aria-label="t('chatList.backToList')"
          data-testid="close-archive"
          @click="archiveOpen = false"
        >
          <ChatIcon name="back" :size="24" />
        </button>
        <h2 class="text-lg font-bold">{{ t('chatList.archived') }}</h2>
      </div>
      <p
        class="mx-4 mb-2 rounded-md bg-primary-soft px-3.5 py-3 text-[13px] text-primary-soft-fg"
        role="note"
        data-testid="archive-note"
      >
        {{ t('chatList.archiveNote') }}
      </p>
      <p v-if="archivedCount === 0" class="px-4 py-6 text-fg-2" data-testid="empty-archive">
        {{ t('chatList.archiveEmpty') }}
      </p>
      <nav v-else class="min-h-0 flex-1 overflow-y-auto" :aria-label="t('chatList.archivedNav')">
        <ConversationRow
          v-for="c in chat.archived"
          :key="c.id"
          :conversation="c"
          :active="c.id === chat.openId"
          :draft="drafts[c.id]"
          :typing="typingIn(c.id)"
        />
      </nav>
    </template>

    <template v-else>
      <ChatSearch ref="searchRef" :scope="searchScope" @active="searchActive = $event">
        <template #filters>
          <div
            class="flex gap-2 overflow-x-auto px-4 pb-3"
            role="group"
            :aria-label="t('chatList.filter')"
          >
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
        </template>
      </ChatSearch>

      <div v-show="!searchActive" class="flex min-h-0 flex-1 flex-col">
        <!-- Laden: Skelett statt eines Sprungs. -->
        <ul
          v-if="!chat.listLoaded && !chat.listError"
          class="flex flex-col gap-2 px-4"
          role="status"
          :aria-label="t('chatList.loading')"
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
          <WButton
            class="mt-3"
            variant="secondary"
            data-testid="reload-list"
            @click="chat.loadList()"
            >{{ t('chatList.retry') }}</WButton
          >
        </div>

        <template v-else>
          <WAlert v-if="actionError" class="mx-4 mb-2" data-testid="list-error">{{
            actionError
          }}</WAlert>

          <p
            v-if="visibleCount === 0 && !(filter === 'all' && archivedCount > 0)"
            class="px-4 py-6 text-fg-2"
            data-testid="empty-list"
          >
            {{ emptyText }}
          </p>
          <p v-else-if="visibleCount === 0" class="px-4 py-3 text-fg-2" data-testid="all-archived">
            {{ t('chatList.allArchived') }}
          </p>

          <nav class="min-h-0 flex-1 overflow-y-auto" :aria-label="t('chatList.nav')">
            <section
              v-if="pinnedVisible.length > 0"
              aria-labelledby="pinned-title"
              data-testid="pinned-section"
            >
              <h2
                id="pinned-title"
                class="px-5 pt-1 pb-1 text-xs font-bold tracking-wide text-fg-2 uppercase"
              >
                {{ t('chatList.pinned') }}
              </h2>
              <ConversationRow
                v-for="c in pinnedVisible"
                :key="c.id"
                :conversation="c"
                :active="c.id === chat.openId"
                :draft="drafts[c.id]"
                :typing="typingIn(c.id)"
              />
            </section>

            <section v-if="regularVisible.length > 0" aria-labelledby="all-title">
              <h2
                id="all-title"
                class="px-5 pt-2 pb-1 text-xs font-bold tracking-wide text-fg-2 uppercase"
                :class="pinnedVisible.length === 0 ? 'sr-only' : ''"
              >
                {{ t('chatList.allChats') }}
              </h2>
              <ConversationRow
                v-for="c in regularVisible"
                :key="c.id"
                :conversation="c"
                :active="c.id === chat.openId"
                :draft="drafts[c.id]"
                :typing="typingIn(c.id)"
              />
            </section>

            <!-- Der Eintrag zum Archiv steht unten und nur ohne Filter. -->
            <button
              v-if="archivedCount > 0 && filter === 'all'"
              type="button"
              class="mt-1 flex min-h-[52px] w-full items-center gap-3 border-t border-divider px-5 py-2.5 text-left hover:bg-surface-2"
              data-testid="open-archive"
              @click="archiveOpen = true"
            >
              <span class="grid w-[52px] place-items-center text-fg-2"
                ><ChatIcon name="archive" :size="26"
              /></span>
              <span class="text-base font-semibold">{{ t('chatList.archived') }}</span>
              <span class="text-sm text-fg-2" data-testid="archive-count">{{ archivedCount }}</span>
              <ChatIcon name="back" :size="18" class="ml-auto rotate-180 text-fg-2" />
            </button>
          </nav>
        </template>
      </div>
    </template>

    <WAlert v-if="archiveOpen && actionError" class="mx-4 mb-2" data-testid="list-error">{{
      actionError
    }}</WAlert>

    <!-- Rückmeldung mit „Rückgängig“ für das Archivieren. Screenreader lesen sie vor (role=status). -->
    <div v-if="notice" class="px-3 pb-3">
      <WToast
        :key="notice.id"
        :message="notice.message"
        :action-label="notice.undo ? t('chatList.undo') : undefined"
        :duration="notice.undo ? 8000 : 4000"
        @action="undo"
        @dismiss="chat.dismissListNotice()"
      />
    </div>
  </section>
</template>
