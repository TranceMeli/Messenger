import { defineStore } from 'pinia'
import { computed, reactive, ref } from 'vue'
import type {
  ChatMessageDto,
  ConversationChangedEvent,
  ConversationSummary,
  MessageCreatedEvent,
  StatusChangedEvent,
  TypingEvent,
} from '@weeoo/models'
import { toApiProblem } from '@weeoo/api-client'
import {
  createChatConnection,
  type ChatConnection,
  type ConnectionState,
} from '@weeoo/signalr-client'
import { firstUnread, type LocalMessage } from '@/lib/chatFormat'
import { clearDrafts } from '@/lib/drafts'
import { api } from '@/services/api'
import { useAuthStore } from '@/stores/auth'

/** Der Verlauf einer geöffneten Unterhaltung. */
export interface Thread {
  messages: ChatMessageDto[]
  /** Eigene Nachrichten, die der Server noch nicht bestätigt hat (optimistisch angezeigt). */
  pending: LocalMessage[]
  loaded: boolean
  loading: boolean
  loadingOlder: boolean
  hasMoreOlder: boolean
  lastSeq: number
  error: string | null
  /** Bis wohin ich beim Öffnen gelesen hatte. */
  readSeqAtOpen: number
  /**
   * Erste Nachricht, die beim Öffnen ungelesen war. Davor sitzt der „Neue Nachrichten“-Trenner. Wird nur beim Öffnen
   * festgelegt: Was erst eintrifft, während man hinsieht, bekommt keinen Trenner.
   */
  unreadBoundary: number | null
  /** Wer gerade tippt: Nutzer-ID zu Name. */
  typing: Record<string, string>
}

const PAGE_SIZE = 50
const TYPING_SHOW_MS = 5000
const TYPING_SEND_EVERY_MS = 3000
const READ_DEBOUNCE_MS = 400
const STATUS_DEBOUNCE_MS = 250
const LIST_DEBOUNCE_MS = 400

function emptyThread(): Thread {
  return {
    messages: [],
    pending: [],
    loaded: false,
    loading: false,
    loadingOlder: false,
    hasMoreOlder: false,
    lastSeq: 0,
    error: null,
    readSeqAtOpen: 0,
    unreadBoundary: null,
    typing: {},
  }
}

function newId(): string {
  return crypto.randomUUID()
}

/**
 * Chat: Liste, Verläufe, Senden, Status, Tippen und die Echtzeitverbindung. REST ist die Quelle der Wahrheit, die
 * Verbindung meldet nur Änderungen. Reißt sie ab, lädt der Store nach dem Wiederverbinden nach, was fehlt.
 */
export const useChatStore = defineStore('chat', () => {
  const auth = useAuthStore()

  const connectionState = ref<ConnectionState>('disconnected')
  const conversations = ref<ConversationSummary[]>([])
  const listLoaded = ref(false)
  const listError = ref<string | null>(null)
  const threads = reactive<Record<string, Thread>>({})
  const openId = ref<string | null>(null)
  /** Ob der Nutzer die geöffnete Unterhaltung gerade wirklich sieht (Tab im Vordergrund). */
  const visible = ref(
    typeof document === 'undefined' ? true : document.visibilityState !== 'hidden',
  )
  /** Ob der Verlauf ganz unten steht. Nur dann gelten neue Nachrichten als gesehen. */
  const atBottom = ref(true)
  /** Gesetzt, wenn die geöffnete Unterhaltung nicht mehr zugänglich ist (Austritt, Entfernung). */
  const lostAccessTo = ref<string | null>(null)
  const blockedIds = ref(new Set<string>())

  let connection: ChatConnection | null = null
  const timers = new Map<string, ReturnType<typeof setTimeout>>()
  const lastTypingSent = new Map<string, number>()

  const me = computed(() => auth.user?.id ?? '')
  /** Ungelesene Nachrichten für das Badge, ohne stummgeschaltete Unterhaltungen. */
  const totalUnread = computed(() =>
    conversations.value.filter((c) => !c.isMuted).reduce((n, c) => n + c.unreadCount, 0),
  )

  function thread(id: string): Thread {
    threads[id] ??= emptyThread()
    return threads[id]
  }

  function debounce(key: string, ms: number, task: () => void) {
    clearTimeout(timers.get(key))
    timers.set(key, setTimeout(task, ms))
  }

  function errorText(e: unknown, fallback: string): string {
    const status = toApiProblem(e).status
    if (status === 404) return 'Diese Unterhaltung ist nicht mehr verfügbar.'
    if (status === 403) return 'In dieser Unterhaltung kannst du nicht mehr schreiben.'
    if (status === 429) return 'Du sendest zu schnell. Bitte warte einen Moment.'
    return toApiProblem(e).title ?? fallback
  }

  // --- Verbindung ----------------------------------------------------------------------------------------------

  async function connect() {
    if (connection) return
    connection = createChatConnection({
      getAccessToken: () => auth.accessToken,
      handlers: {
        onMessageCreated: onMessageCreated,
        onStatusChanged: onStatusChanged,
        onTyping: onTyping,
        onConversationChanged: onConversationChanged,
        onConnected: onConnected,
        onStateChanged: (s) => (connectionState.value = s),
      },
    })
    await connection.start()
  }

  async function disconnect() {
    const current = connection
    connection = null
    await current?.stop()
    connectionState.value = 'disconnected'
  }

  async function onConnected(wasReconnect: boolean) {
    // Nach jedem (Wieder-)Verbinden stimmt der Stand nur, wenn er neu geladen wird: Zwischenzeitlich kann viel passiert sein.
    await Promise.allSettled([loadList(), loadBlocked()])
    if (wasReconnect && openId.value) await catchUp(openId.value)
  }

  // --- Liste ---------------------------------------------------------------------------------------------------

  async function loadList() {
    try {
      const result = await api.chat.list()
      conversations.value = result.conversations
      listError.value = null
      listLoaded.value = true
      // Hat die geöffnete Unterhaltung den Zugriff verloren (Austritt, Entfernung), sagt der Store es der Ansicht.
      if (openId.value && !conversations.value.some((c) => c.id === openId.value))
        lostAccessTo.value = openId.value
    } catch (e) {
      listError.value = errorText(e, 'Die Chats konnten nicht geladen werden.')
    }
  }

  async function loadBlocked() {
    try {
      blockedIds.value = new Set((await api.blocks.list()).map((b) => b.userId))
    } catch {
      // Ohne Blockliste werden Nachrichten eben nicht eingeklappt. Der Server liefert sie in Verläufen trotzdem markiert.
    }
  }

  function summary(id: string): ConversationSummary | undefined {
    return conversations.value.find((c) => c.id === id)
  }

  /** Öffnet oder legt die private Unterhaltung an und lädt die Liste, damit sie dort erscheint. Gibt ihre ID zurück. */
  async function startDirect(userId: string): Promise<string> {
    const id = await api.chat.startDirect(userId)
    await loadList()
    return id
  }

  // --- Verlauf -------------------------------------------------------------------------------------------------

  /** Öffnet eine Unterhaltung: Verlauf laden, als gelesen markieren. */
  async function openConversation(id: string) {
    openId.value = id
    atBottom.value = true
    lostAccessTo.value = null
    const t = thread(id)
    t.readSeqAtOpen = summary(id)?.lastReadSeq ?? t.readSeqAtOpen
    if (!t.loaded) await loadLatest(id)
    else await catchUp(id)
    t.unreadBoundary = firstUnread(t.messages, t.readSeqAtOpen)
    markRead(id)
  }

  function closeConversation(id: string) {
    if (openId.value === id) openId.value = null
  }

  async function loadLatest(id: string) {
    const t = thread(id)
    t.loading = true
    t.error = null
    try {
      const page = await api.chat.messages(id, { limit: PAGE_SIZE })
      t.messages = page.messages
      t.hasMoreOlder = page.hasMore
      t.lastSeq = page.lastSeq
      t.loaded = true
    } catch (e) {
      t.error = errorText(e, 'Die Nachrichten konnten nicht geladen werden.')
    } finally {
      t.loading = false
    }
  }

  /** Blättert nach oben. Gibt zurück, wie viele Nachrichten dazukamen (für die Scrollposition). */
  async function loadOlder(id: string): Promise<number> {
    const t = thread(id)
    const oldest = t.messages[0]
    if (!oldest || !t.hasMoreOlder || t.loadingOlder) return 0
    t.loadingOlder = true
    try {
      const page = await api.chat.messages(id, { before: oldest.seq, limit: PAGE_SIZE })
      t.messages = [...page.messages, ...t.messages]
      t.hasMoreOlder = page.hasMore
      return page.messages.length
    } catch (e) {
      t.error = errorText(e, 'Ältere Nachrichten konnten nicht geladen werden.')
      return 0
    } finally {
      t.loadingOlder = false
    }
  }

  /** Holt nach, was seit dem letzten bekannten Stand passiert ist (nach einer Pause oder bei einer Lücke). */
  async function catchUp(id: string) {
    const t = thread(id)
    if (!t.loaded) return
    try {
      let more = true
      while (more) {
        const page = await api.chat.messages(id, { afterSeq: t.lastSeq, limit: 100 })
        merge(id, page.messages)
        more = page.hasMore && page.messages.length > 0
      }
      t.error = null
    } catch (e) {
      t.error = errorText(e, 'Neue Nachrichten konnten nicht geladen werden.')
    }
  }

  /** Fügt Nachrichten ein oder aktualisiert vorhandene (Status). Ordnung nach Nummer, keine Dubletten. */
  function merge(id: string, incoming: ChatMessageDto[]) {
    const t = thread(id)
    const bySeq = new Map(t.messages.map((m) => [m.seq, m]))
    for (const m of incoming) bySeq.set(m.seq, m)
    t.messages = [...bySeq.values()].sort((a, b) => a.seq - b.seq)
    t.lastSeq = Math.max(t.lastSeq, ...incoming.map((m) => m.seq))
    // Bestätigte Nachrichten sind nicht mehr vorläufig.
    const confirmed = new Set(incoming.map((m) => m.clientMessageId).filter(Boolean))
    if (confirmed.size > 0) t.pending = t.pending.filter((p) => !confirmed.has(p.id))
  }

  // --- Senden --------------------------------------------------------------------------------------------------

  /** Zeigt die Nachricht sofort an und sendet sie. Scheitert das Senden, bleibt sie sichtbar mit „Erneut senden“. */
  async function send(id: string, body: string) {
    const text = body.trim()
    if (!text) return
    const t = thread(id)
    const local: LocalMessage = {
      id: newId(),
      body: text,
      createdAt: new Date().toISOString(),
      state: 'pending',
    }
    t.pending.push(local)
    await deliver(id, local)
  }

  async function retry(id: string, localId: string) {
    const local = thread(id).pending.find((p) => p.id === localId)
    if (!local) return
    local.state = 'pending'
    local.error = undefined
    // Dieselbe ID: Ist die Nachricht doch angekommen, liefert der Server die gespeicherte statt einer zweiten.
    await deliver(id, local)
  }

  function discard(id: string, localId: string) {
    const t = thread(id)
    t.pending = t.pending.filter((p) => p.id !== localId)
  }

  async function deliver(id: string, local: LocalMessage) {
    const t = thread(id)
    try {
      const saved = await api.chat.send(id, local.id, local.body)
      merge(id, [saved])
      t.pending = t.pending.filter((p) => p.id !== local.id)
      touchSummaryWithOwn(id, saved)
    } catch (e) {
      const current = t.pending.find((p) => p.id === local.id)
      if (current) {
        current.state = 'failed'
        current.error = errorText(e, 'Die Nachricht konnte nicht gesendet werden.')
      }
    }
  }

  function touchSummaryWithOwn(id: string, m: ChatMessageDto) {
    const c = summary(id)
    if (!c) return
    c.lastMessage = {
      seq: m.seq,
      body: m.body,
      senderId: m.senderId,
      senderName: m.senderName,
      isMine: true,
      senderBlockedByMe: false,
      createdAt: m.createdAt,
      status: m.status,
    }
    c.activityAt = m.createdAt
    c.lastReadSeq = Math.max(c.lastReadSeq, m.seq)
    sortList()
  }

  function sortList() {
    conversations.value = [...conversations.value].sort((a, b) =>
      b.activityAt.localeCompare(a.activityAt),
    )
  }

  // --- Echtzeit-Ereignisse -------------------------------------------------------------------------------------

  async function onMessageCreated(e: MessageCreatedEvent) {
    const mine = e.senderId === me.value
    const t = threads[e.conversationId]
    // Wer eine Nachricht sendet, tippt nicht mehr. Das gilt auch für Unterhaltungen, die gerade nicht offen sind.
    if (t) delete t.typing[e.senderId]

    if (t?.loaded) {
      if (e.seq <= t.lastSeq) {
        // Schon bekannt, etwa durch die Antwort auf das eigene Senden.
      } else if (mine || e.seq !== t.lastSeq + 1) {
        // Eigene Nachrichten anderer Geräte und Lücken holt der Verlauf selbst: Nur er kennt Status und Zuordnung.
        await catchUp(e.conversationId)
      } else {
        merge(e.conversationId, [asMessage(e)])
      }
    }

    const c = summary(e.conversationId)
    if (!c) {
      debounce('list', LIST_DEBOUNCE_MS, () => void loadList())
      return
    }

    const blocked = blockedIds.value.has(e.senderId)
    c.lastMessage = {
      seq: e.seq,
      body: e.body,
      senderId: e.senderId,
      senderName: e.senderName,
      isMine: mine,
      senderBlockedByMe: blocked,
      createdAt: e.createdAt,
      status: mine ? 'Sent' : null,
    }
    c.activityAt = e.createdAt
    const watching = openId.value === e.conversationId && visible.value && atBottom.value
    if (!mine && !blocked && !watching) c.unreadCount += 1
    sortList()

    if (!mine) {
      // Die Nachricht ist angekommen. Wer sie gerade sieht, hat sie auch gelesen.
      void connection?.delivered(e.conversationId, e.seq)
      if (watching) markRead(e.conversationId)
    }
  }

  function asMessage(e: MessageCreatedEvent): ChatMessageDto {
    return {
      id: e.messageId,
      conversationId: e.conversationId,
      seq: e.seq,
      senderId: e.senderId,
      senderName: e.senderName,
      body: e.body,
      createdAt: e.createdAt,
      isMine: false,
      senderBlockedByMe: blockedIds.value.has(e.senderId),
      clientMessageId: null,
      status: null,
      readCount: null,
      recipientCount: null,
    }
  }

  function onStatusChanged(e: StatusChangedEvent) {
    const t = threads[e.conversationId]
    if (t?.loaded)
      debounce(
        `status-${e.conversationId}`,
        STATUS_DEBOUNCE_MS,
        () => void refreshStatuses(e.conversationId),
      )
    debounce('list', LIST_DEBOUNCE_MS, () => void loadList())
  }

  /** Lädt die eigenen, noch nicht vollständig gelesenen Nachrichten neu, um Haken und „Gelesen von n“ zu aktualisieren. */
  async function refreshStatuses(id: string) {
    const t = threads[id]
    if (!t?.loaded) return
    const open = t.messages.find((m) => m.isMine && m.status !== 'Read')
    if (!open) return
    try {
      const page = await api.chat.messages(id, { afterSeq: open.seq - 1, limit: 100 })
      merge(id, page.messages)
    } catch {
      // Der nächste Abruf holt den Stand nach.
    }
  }

  function onTyping(e: TypingEvent) {
    if (e.userId === me.value || blockedIds.value.has(e.userId)) return
    const t = thread(e.conversationId)
    t.typing[e.userId] = e.displayName
    const key = `typing-${e.conversationId}-${e.userId}`
    debounce(key, TYPING_SHOW_MS, () => delete thread(e.conversationId).typing[e.userId])
  }

  async function onConversationChanged(e: ConversationChangedEvent) {
    await loadList()
    const id = e.conversationId
    if (id && threads[id]?.loaded) {
      if (e.reason === 'Revoked') {
        // Der Server hat den Zugriff schon beendet. Lokale Reste verschwinden mit.
        delete threads[id]
        if (openId.value === id) lostAccessTo.value = id
      } else {
        debounce(`status-${id}`, STATUS_DEBOUNCE_MS, () => void refreshStatuses(id))
      }
    }
  }

  // --- Lesen, Tippen, Stummschalten ----------------------------------------------------------------------------

  function setAtBottom(value: boolean) {
    atBottom.value = value
    if (value && openId.value) markRead(openId.value)
  }

  function setVisible(value: boolean) {
    visible.value = value
    if (value && openId.value) markRead(openId.value)
  }

  /** Markiert die Unterhaltung als gelesen, sobald der Nutzer sie sieht. Gebündelt, damit Schreibwellen nicht fluten. */
  function markRead(id: string) {
    if (!visible.value || !atBottom.value || openId.value !== id) return
    debounce(`read-${id}`, READ_DEBOUNCE_MS, () => void doMarkRead(id))
  }

  async function doMarkRead(id: string) {
    const t = threads[id]
    const c = summary(id)
    if (!t?.loaded || !c) return
    const upTo = t.lastSeq
    if (upTo <= c.lastReadSeq && c.unreadCount === 0) return
    try {
      await api.chat.read(id, upTo)
      c.unreadCount = 0
      c.lastReadSeq = Math.max(c.lastReadSeq, upTo)
    } catch {
      // Beim nächsten Öffnen oder Eintreffen einer Nachricht wird es erneut versucht.
    }
  }

  /** Meldet höchstens alle paar Sekunden, dass getippt wird. */
  function typing(id: string) {
    const now = Date.now()
    if (now - (lastTypingSent.get(id) ?? 0) < TYPING_SEND_EVERY_MS) return
    lastTypingSent.set(id, now)
    void connection?.typing(id)
  }

  async function setMuted(id: string, muted: boolean) {
    const c = summary(id)
    if (!c) return
    const before = c.isMuted
    c.isMuted = muted
    try {
      await api.chat.mute(id, muted)
    } catch (e) {
      c.isMuted = before
      throw e
    }
  }

  const firstUnreadSeq = (id: string) => {
    return threads[id]?.unreadBoundary ?? null
  }

  function reset() {
    for (const timer of timers.values()) clearTimeout(timer)
    timers.clear()
    lastTypingSent.clear()
    for (const key of Object.keys(threads)) delete threads[key]
    conversations.value = []
    listLoaded.value = false
    listError.value = null
    openId.value = null
    lostAccessTo.value = null
    blockedIds.value = new Set()
    clearDrafts()
    void disconnect()
  }

  return {
    connectionState,
    atBottom,
    conversations,
    listLoaded,
    listError,
    threads,
    openId,
    visible,
    lostAccessTo,
    blockedIds,
    totalUnread,
    connect,
    disconnect,
    startDirect,
    loadList,
    thread,
    summary,
    openConversation,
    closeConversation,
    loadLatest,
    loadOlder,
    catchUp,
    send,
    retry,
    discard,
    setVisible,
    markRead,
    typing,
    setMuted,
    setAtBottom,
    firstUnreadSeq,
    reset,
  }
})
