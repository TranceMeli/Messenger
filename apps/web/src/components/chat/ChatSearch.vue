<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import type { SearchResult, SearchScope } from '@weeoo/models'
import { WAlert, WAvatar } from '@weeoo/ui'
import { api } from '@/services/api'
import { formatListTime } from '@/lib/chatFormat'
import { toFormError } from '@/lib/errors'
import { forgetSearch, recentSearches, rememberSearch } from '@/lib/recentSearches'
import { topicStyle } from '@/lib/topics'
import ChatIcon from './ChatIcon.vue'

const props = defineProps<{ scope: SearchScope }>()
/** Die Chat-Liste blendet sich aus, solange die Suche etwas anzeigt. */
const emit = defineEmits<{ active: [value: boolean] }>()

const DEBOUNCE_MS = 300
const MIN_TERM = 2

const input = ref<HTMLInputElement | null>(null)
const root = ref<HTMLElement | null>(null)
const query = ref('')
const focused = ref(false)
const result = ref<SearchResult | null>(null)
const loading = ref(false)
const error = ref<string | null>(null)

let timer: ReturnType<typeof setTimeout> | undefined
let controller: AbortController | undefined

/** Wie der Server: Wörter aus Buchstaben und Ziffern, mindestens zwei Zeichen. Alles andere ist kein Suchbegriff. */
function hasTerm(text: string) {
  return (text.match(/[\p{L}\p{N}]+/gu) ?? []).some((t) => t.length >= MIN_TERM)
}

const searchable = computed(() => hasTerm(query.value))
const showPanel = computed(() => focused.value || query.value.trim() !== '')
const showRecent = computed(() => query.value.trim() === '' && recentSearches.length > 0)

watch(showPanel, (v) => emit('active', v), { immediate: true })

async function run() {
  controller?.abort()
  if (!searchable.value) {
    result.value = null
    loading.value = false
    error.value = null
    return
  }
  const asked = query.value
  controller = new AbortController()
  loading.value = true
  error.value = null
  try {
    const found = await api.search.query(asked, props.scope, controller.signal)
    // Eine ältere Antwort darf eine neuere Eingabe nie überschreiben.
    if (asked !== query.value) return
    result.value = found
    loading.value = false
  } catch (e) {
    if (asked !== query.value || (e as { code?: string }).code === 'ERR_CANCELED') return
    error.value = toFormError(e).message
    result.value = null
    loading.value = false
  }
}

function schedule() {
  clearTimeout(timer)
  if (!searchable.value) {
    void run()
    return
  }
  loading.value = true
  timer = setTimeout(() => void run(), DEBOUNCE_MS)
}

watch(query, schedule)
watch(
  () => props.scope,
  () => {
    if (searchable.value) void run()
  },
)

function clear() {
  query.value = ''
  input.value?.focus()
}

function pick(text: string) {
  query.value = text
  input.value?.focus()
}

/** Die Suche bleibt offen, solange der Fokus irgendwo darin liegt (Eingabe, Filter, Treffer, Verlauf). */
function onFocusOut(e: FocusEvent) {
  if (root.value && e.relatedTarget instanceof Node && root.value.contains(e.relatedTarget)) return
  focused.value = false
}

function onEscape() {
  if (query.value) query.value = ''
  else input.value?.blur()
}

function remember() {
  rememberSearch(query.value)
}

const total = computed(() =>
  result.value ? result.value.chats.length + result.value.messages.length : 0,
)
const summary = computed(() => {
  if (loading.value || !result.value) return ''
  if (total.value === 0) return 'Keine Treffer.'
  return total.value === 1 ? '1 Treffer.' : `${total.value} Treffer.`
})

function chatTopic(topic: string | null) {
  return topicStyle(topic ?? 'General')
}

defineExpose({ focus: () => input.value?.focus() })

onBeforeUnmount(() => {
  clearTimeout(timer)
  controller?.abort()
})
</script>

<template>
  <div
    ref="root"
    class="flex min-h-0 flex-col"
    :class="showPanel ? 'flex-1' : ''"
    @focusout="onFocusOut"
  >
    <div class="px-4 pb-3">
      <div
        class="flex min-h-11 items-center gap-2 rounded-full bg-surface-2 px-3.5 focus-within:ring-2 focus-within:ring-focus"
      >
        <ChatIcon name="search" :size="18" class="shrink-0 text-fg-2" />
        <input
          ref="input"
          v-model="query"
          type="search"
          class="min-w-0 flex-1 bg-transparent py-2 text-base outline-none focus-visible:outline-none! placeholder:text-fg-2 [&::-webkit-search-cancel-button]:hidden"
          placeholder="Suchen"
          aria-label="Chats und Nachrichten durchsuchen"
          autocomplete="off"
          maxlength="100"
          data-testid="search-input"
          @focus="focused = true"
          @keydown.escape.prevent="onEscape"
        />
        <button
          v-if="query"
          type="button"
          class="grid size-8 shrink-0 place-items-center rounded-full text-fg-2 hover:bg-surface-3"
          aria-label="Suche leeren"
          data-testid="search-clear"
          @click="clear"
        >
          <ChatIcon name="close" :size="16" />
        </button>
      </div>
    </div>

    <!-- Die Filter der Chat-Liste (Alle, Gruppen, Privat) gelten auch für die Suche. -->
    <slot name="filters" />

    <div v-if="showPanel" class="min-h-0 flex-1 overflow-y-auto" data-testid="search-panel">
      <!-- Verlauf: nur, solange nichts eingegeben ist. -->
      <section v-if="showRecent" aria-labelledby="recent-title" data-testid="recent-searches">
        <h2
          id="recent-title"
          class="px-5 pt-1 pb-1 text-xs font-bold tracking-wide text-fg-2 uppercase"
        >
          Zuletzt gesucht
        </h2>
        <ul>
          <li v-for="text in recentSearches" :key="text" class="flex items-center">
            <button
              type="button"
              class="flex min-h-11 min-w-0 flex-1 items-center gap-3 px-5 text-left hover:bg-surface-2"
              @click="pick(text)"
            >
              <ChatIcon name="clock" :size="18" class="shrink-0 text-fg-2" />
              <span class="truncate">{{ text }}</span>
            </button>
            <button
              type="button"
              class="mr-3 grid size-11 shrink-0 place-items-center rounded-md text-fg-2 hover:bg-surface-2"
              :aria-label="`„${text}“ aus dem Verlauf entfernen`"
              @click="forgetSearch(text)"
            >
              <ChatIcon name="close" :size="16" />
            </button>
          </li>
        </ul>
      </section>

      <p
        v-else-if="query.trim() === ''"
        class="px-5 py-4 text-sm text-fg-2"
        data-testid="search-hint"
      >
        Suche nach Namen von Gruppen und Personen und nach Text in deinen Nachrichten.
      </p>

      <p v-else-if="!searchable" class="px-5 py-4 text-sm text-fg-2" data-testid="search-short">
        Gib mindestens zwei Buchstaben oder Ziffern ein.
      </p>

      <WAlert v-else-if="error" class="mx-4" data-testid="search-error">{{ error }}</WAlert>

      <p
        v-else-if="loading && !result"
        class="px-5 py-4 text-sm text-fg-2"
        role="status"
        data-testid="search-loading"
      >
        Suche läuft …
      </p>

      <template v-else-if="result">
        <p class="sr-only" role="status" aria-live="polite">{{ summary }}</p>
        <p v-if="total === 0" class="px-5 py-4 text-fg-2" data-testid="search-empty">
          Keine Treffer für „{{ result.query }}“. Gesucht wird in deinen Chats ab dem Tag deines
          Beitritts.
        </p>

        <section
          v-if="result.chats.length > 0"
          aria-labelledby="hits-chats"
          data-testid="search-chats"
        >
          <h2
            id="hits-chats"
            class="px-5 pt-1 pb-1 text-xs font-bold tracking-wide text-fg-2 uppercase"
          >
            Chats
          </h2>
          <RouterLink
            v-for="c in result.chats"
            :key="c.conversationId"
            :to="`/chat/${c.conversationId}`"
            class="flex min-h-[60px] items-center gap-3 px-4 py-2 hover:bg-surface-2 focus-visible:ring-2 focus-visible:ring-focus focus-visible:outline-none"
            :data-testid="`chat-hit-${c.conversationId}`"
            @click="remember"
          >
            <WAvatar
              :name="c.title"
              :shape="c.type === 'Group' ? 'rounded' : 'circle'"
              :size="44"
              :background="c.type === 'Group' ? chatTopic(c.topic).background : undefined"
              :foreground="c.type === 'Group' ? chatTopic(c.topic).foreground : undefined"
            />
            <span class="min-w-0 flex-1">
              <span class="block truncate font-semibold">{{ c.title }}</span>
              <span class="block text-sm text-fg-2">
                {{ c.type === 'Group' ? 'Gruppe' : 'Privat'
                }}<template v-if="c.isArchived"> · Archiviert</template>
              </span>
            </span>
          </RouterLink>
        </section>

        <section
          v-if="result.messages.length > 0"
          aria-labelledby="hits-messages"
          data-testid="search-messages"
        >
          <h2
            id="hits-messages"
            class="px-5 pt-3 pb-1 text-xs font-bold tracking-wide text-fg-2 uppercase"
          >
            Nachrichten
          </h2>
          <RouterLink
            v-for="m in result.messages"
            :key="m.messageId"
            :to="{ path: `/chat/${m.conversationId}`, query: { m: String(m.seq) } }"
            class="block px-5 py-2.5 hover:bg-surface-2 focus-visible:ring-2 focus-visible:ring-focus focus-visible:outline-none"
            :data-testid="`message-hit-${m.seq}`"
            @click="remember"
          >
            <span class="flex items-baseline justify-between gap-2">
              <span class="truncate font-semibold">
                {{ m.conversationTitle
                }}<span v-if="m.isArchived" class="font-normal text-fg-2"> · Archiviert</span>
              </span>
              <time class="shrink-0 text-xs text-fg-2">{{ formatListTime(m.createdAt) }}</time>
            </span>
            <span class="block text-sm text-fg-2">{{ m.isMine ? 'Du' : m.senderName }}</span>
            <span
              v-if="m.attachmentFileName"
              class="mt-0.5 flex items-center gap-1.5 text-sm text-fg-2"
            >
              <ChatIcon name="clip" :size="14" class="shrink-0" />
              <span class="truncate">{{ m.attachmentFileName }}</span>
            </span>
            <!-- Stücke mit Markierung statt HTML: Nachrichtentext wird nie als Markup eingesetzt. -->
            <span class="mt-0.5 block text-sm break-words" data-testid="hit-snippet">
              <template v-for="(part, i) in m.snippet" :key="i"
                ><mark
                  v-if="part.match"
                  class="rounded bg-primary-soft px-0.5 font-bold text-primary-soft-fg"
                  >{{ part.text }}</mark
                ><template v-else>{{ part.text }}</template></template
              >
            </span>
          </RouterLink>
        </section>

        <p v-if="result.hasMore" class="px-5 py-3 text-sm text-fg-2" data-testid="search-more">
          Es gibt noch mehr Treffer. Mit einem genaueren Begriff findest du die richtige Nachricht
          schneller.
        </p>
      </template>
    </div>
  </div>
</template>
