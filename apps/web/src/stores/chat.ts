import { defineStore } from 'pinia'
import { computed, reactive, ref } from 'vue'
import type {
  ChatMessageDto,
  ConversationChangedEvent,
  ConversationSummary,
  MessageCreatedEvent,
  MessageDeletedEvent,
  MessageEditedEvent,
  ReactionsChangedEvent,
  ReplyPreview,
  StatusChangedEvent,
  TypingEvent,
} from '@weeoo/models'
import { toApiProblem } from '@weeoo/api-client'
import {
  createChatConnection,
  type ChatConnection,
  type ConnectionState,
} from '@weeoo/signalr-client'
import { firstUnread, quoteText, type LocalMessage } from '@/lib/chatFormat'
import { checkFile, kindOfFile, MAX_ATTACHMENT_BYTES, formatBytes } from '@/lib/attachments'
import { clearDrafts } from '@/lib/drafts'
import { syncPushSubscription } from '@/lib/push'
import { parseUtc } from '@/lib/time'
import { clearRecentSearches } from '@/lib/recentSearches'
import { clearMediaCache, forgetAttachment } from '@/lib/mediaCache'
import { api } from '@/services/api'
import { useAuthStore } from '@/stores/auth'
import { useSettingsStore } from '@/stores/settings'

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
  /** Laufende Uploads, damit sich einer abbrechen lässt. */
  const uploads = new Map<string, AbortController>()
  const lastTypingSent = new Map<string, number>()

  const me = computed(() => auth.user?.id ?? '')
  /** Ungelesene Nachrichten für das Badge, ohne stummgeschaltete Unterhaltungen. */
  const totalUnread = computed(() =>
    conversations.value
      .filter((c) => !c.isMuted && !c.isArchived)
      .reduce((n, c) => n + c.unreadCount, 0),
  )

  /** Angeheftete Chats, die früher angehefteten zuerst. */
  const pinned = computed(() =>
    conversations.value
      .filter((c) => !c.isArchived && c.pinnedAt)
      .sort((a, b) => a.pinnedAt!.localeCompare(b.pinnedAt!)),
  )
  /** Die Hauptliste: weder angeheftet noch archiviert, die neueste Aktivität zuerst (wie vom Server geliefert). */
  const regular = computed(() => conversations.value.filter((c) => !c.isArchived && !c.pinnedAt))
  const archived = computed(() => conversations.value.filter((c) => c.isArchived))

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
        onMessageEdited: onMessageEdited,
        onMessageDeleted: onMessageDeleted,
        onReactionsChanged: onReactionsChanged,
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
    // Gehört ein vorhandenes Abonnement dieses Browsers dem angemeldeten Nutzer? Fragt nie nach einer Erlaubnis.
    void syncPushSubscription()
    if (openId.value) {
      // Auch beim ersten Verbinden: Zwischen dem Laden des Verlaufs und dem Stehen der Verbindung kann eine Nachricht
      // eingetroffen sein, die kein Ereignis mehr bekommt (zum Beispiel direkt nach dem Neuladen der Seite).
      await catchUp(openId.value)
      if (wasReconnect) {
        // Bearbeitungen und Löschungen älterer Nachrichten verpasst „nach Nummer nachladen“. Die neuesten Nachrichten
        // werden deshalb noch einmal geholt und über die vorhandenen gelegt.
        await refreshRecent(openId.value)
      }
    }
  }

  /** Lädt die neuesten Nachrichten neu und aktualisiert damit geänderte oder gelöschte. */
  async function refreshRecent(id: string) {
    const t = threads[id]
    if (!t?.loaded) return
    try {
      const page = await api.chat.messages(id, { limit: PAGE_SIZE })
      merge(id, page.messages)
    } catch {
      // Der nächste Abruf holt den Stand nach.
    }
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
    // Der Trenner „Neue Nachrichten“ steht gleich nach dem Laden fest. Käme er erst nach dem Nachholen, würde die Liste
    // dadurch noch einmal nach unten springen, auch nach einem Sprung aus der Suche.
    t.unreadBoundary = firstUnread(t.messages, t.readSeqAtOpen)
    // Auch frisch geladen: Eine Nachricht, die während des Ladens eintraf, bekam kein Ereignis (der Verlauf war noch nicht
    // da) und steht nicht in der Antwort, die vor ihr entstand. Ein Abruf nach der letzten Nummer holt sie.
    await catchUp(id)
    t.unreadBoundary ??= firstUnread(t.messages, t.readSeqAtOpen)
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
        // Gibt es nichts Neues, bleibt die Liste unberührt. Ein neues Feld gleichen Inhalts würde die Anzeige sonst nach
        // unten springen lassen, etwa mitten in einem Sprung aus der Suche.
        if (page.messages.length === 0) break
        merge(id, page.messages)
        more = page.hasMore
      }
      t.error = null
    } catch (e) {
      t.error = errorText(e, 'Neue Nachrichten konnten nicht geladen werden.')
    }
  }

  /**
   * Welche Fassung einer Nachricht gilt, wenn zwei vorliegen. Eine Antwort des Servers kann veraltet ankommen (etwa ein
   * Statusabruf, der vor dem Löschen oder Bearbeiten losging und danach eintrifft). Löschen ist endgültig, und ein
   * älterer Text überschreibt keinen neueren. Alles andere (Status, Reaktionen) nimmt den neuen Stand.
   */
  function newerOf(old: ChatMessageDto | undefined, next: ChatMessageDto): ChatMessageDto {
    if (!old) return next
    if (old.isDeleted && !next.isDeleted) return old
    if (
      !next.isDeleted &&
      old.editedAt &&
      (!next.editedAt || parseUtc(next.editedAt) < parseUtc(old.editedAt))
    )
      return { ...next, body: old.body, editedAt: old.editedAt }
    return next
  }

  /** Fügt Nachrichten ein oder aktualisiert vorhandene (Status). Ordnung nach Nummer, keine Dubletten. */
  function merge(id: string, incoming: ChatMessageDto[]) {
    const t = thread(id)
    const bySeq = new Map(t.messages.map((m) => [m.seq, m]))
    for (const m of incoming) bySeq.set(m.seq, newerOf(bySeq.get(m.seq), m))
    t.messages = [...bySeq.values()].sort((a, b) => a.seq - b.seq)
    t.lastSeq = Math.max(t.lastSeq, ...incoming.map((m) => m.seq))
    // Bestätigte Nachrichten sind nicht mehr vorläufig.
    const confirmed = new Set(incoming.map((m) => m.clientMessageId).filter(Boolean))
    if (confirmed.size > 0) t.pending = t.pending.filter((p) => !confirmed.has(p.id))
  }

  // --- Senden --------------------------------------------------------------------------------------------------

  /** Zeigt die Nachricht sofort an und sendet sie. Scheitert das Senden, bleibt sie sichtbar mit „Erneut senden“. */
  async function send(id: string, body: string, replyTo?: ReplyPreview) {
    const text = body.trim()
    if (!text) return
    const t = thread(id)
    const local: LocalMessage = {
      id: newId(),
      body: text,
      createdAt: new Date().toISOString(),
      state: 'pending',
      replyToMessageId: replyTo?.messageId,
      replyTo,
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
    await (local.file ? deliverAttachment(id, local) : deliver(id, local))
  }

  function discard(id: string, localId: string) {
    const t = thread(id)
    const local = t.pending.find((p) => p.id === localId)
    if (local) releasePreview(local)
    t.pending = t.pending.filter((p) => p.id !== localId)
  }

  // --- Dateien senden ------------------------------------------------------------------------------------------

  function releasePreview(local: LocalMessage) {
    if (local.attachment?.previewUrl) URL.revokeObjectURL(local.attachment.previewUrl)
  }

  /**
   * Sendet eine Datei mit optionalem Text. Offensichtlich Falsches (zu groß, falscher Typ) wird gar nicht erst
   * hochgeladen, sondern erscheint sofort als Fehler an der Nachricht. Alles Übrige prüft der Server am Inhalt.
   */
  async function sendAttachment(id: string, file: File, caption = '', replyTo?: ReplyPreview) {
    const t = thread(id)
    const kind = kindOfFile(file)
    const local: LocalMessage = {
      id: newId(),
      body: caption.trim(),
      createdAt: new Date().toISOString(),
      state: 'pending',
      replyToMessageId: replyTo?.messageId,
      replyTo,
      file,
      progress: 0,
      attachment: {
        name: file.name,
        size: file.size,
        kind,
        previewUrl:
          kind === 'Image' && typeof URL.createObjectURL === 'function'
            ? URL.createObjectURL(file)
            : undefined,
      },
    }
    t.pending.push(local)

    const problem = checkFile(file)
    if (problem) {
      const current = t.pending.find((p) => p.id === local.id)!
      current.state = 'failed'
      current.error = problem
      current.retryable = false
      return
    }
    await deliverAttachment(id, local)
  }

  /** Die Fehlermeldung zu einem gescheiterten Upload. Sagt, ob ein neuer Versuch helfen kann. */
  function uploadError(e: unknown): { text: string; retryable: boolean } {
    const problem = toApiProblem(e)
    if (problem.status === 413)
      return {
        text: `Zu groß. Erlaubt sind bis zu ${formatBytes(MAX_ATTACHMENT_BYTES)}.`,
        retryable: false,
      }
    if (problem.status === 400 || problem.status === 409)
      return { text: problem.title ?? 'Die Datei wurde nicht angenommen.', retryable: false }
    if (problem.status === 404 || problem.status === 403)
      return { text: 'In dieser Unterhaltung kannst du nichts mehr senden.', retryable: false }
    if (problem.status === 429)
      return { text: 'Du sendest zu schnell. Bitte warte einen Moment.', retryable: true }
    return { text: problem.title ?? 'Keine Verbindung.', retryable: true }
  }

  async function deliverAttachment(id: string, local: LocalMessage) {
    const t = thread(id)
    const controller = new AbortController()
    uploads.set(local.id, controller)
    local.progress = 0
    try {
      const saved = await api.chat.sendAttachment(id, local.id, local.file!, {
        caption: local.body || undefined,
        replyToMessageId: local.replyToMessageId,
        signal: controller.signal,
        onProgress: (percent) => {
          const current = t.pending.find((p) => p.id === local.id)
          if (current) current.progress = percent
        },
      })
      merge(id, [saved])
      discard(id, local.id)
      touchSummaryWithOwn(id, saved)
    } catch (e) {
      const current = t.pending.find((p) => p.id === local.id)
      if (!current) return
      if (controller.signal.aborted) {
        // Der Nutzer hat abgebrochen: Die Nachricht verschwindet ohne Fehlermeldung.
        discard(id, local.id)
        return
      }
      const { text, retryable } = uploadError(e)
      current.state = 'failed'
      current.error = text
      current.retryable = retryable
    } finally {
      uploads.delete(local.id)
    }
  }

  /** Bricht einen laufenden Upload ab. */
  function cancelUpload(id: string, localId: string) {
    const controller = uploads.get(localId)
    if (controller) controller.abort()
    else discard(id, localId)
  }

  async function deliver(id: string, local: LocalMessage) {
    const t = thread(id)
    try {
      const saved = await api.chat.send(id, local.id, local.body, local.replyToMessageId)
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

  // --- Bearbeiten und Löschen ----------------------------------------------------------------------------------

  /** Ändert den Text. Fehler (zu alt, nicht erlaubt) gehen an den Aufrufer, der sie anzeigt. */
  async function editMessage(id: string, seq: number, body: string) {
    const saved = await api.chat.editMessage(id, seq, body.trim())
    merge(id, [saved])
    syncLastMessage(id, saved)
  }

  /** Löscht für alle. Die Anzeige wechselt erst, wenn der Server zugestimmt hat. */
  async function deleteMessage(id: string, seq: number) {
    await api.chat.deleteMessage(id, seq)
    const own = thread(id).messages.find((m) => m.seq === seq)
    applyDeleted(id, seq, own ? !own.isMine : false)
  }

  // --- Reaktionen ----------------------------------------------------------------------------------------------

  /**
   * Setzt oder entfernt meine Reaktion. Die Anzeige wechselt sofort und kehrt zurück, wenn der Server ablehnt. Mit der
   * Antwort des Servers stimmen die Zähler wieder, auch wenn jemand gleichzeitig reagiert hat.
   */
  async function toggleReaction(id: string, seq: number, emoji: string) {
    const message = threads[id]?.messages.find((m) => m.seq === seq)
    if (!message || message.isDeleted) return
    const before = message.reactions ?? []
    const mine = before.some((r) => r.emoji === emoji && r.mine)
    message.reactions = applyReaction(before, emoji, !mine)
    try {
      message.reactions = await api.chat.setReaction(id, seq, emoji, !mine)
    } catch (e) {
      message.reactions = before
      throw e
    }
  }

  /** Dieselbe Rechnung wie auf dem Server, nur für die sofortige Anzeige. Die feste Reihenfolge übernimmt die Antwort. */
  function applyReaction(
    reactions: NonNullable<ChatMessageDto['reactions']>,
    emoji: string,
    active: boolean,
  ) {
    const next = reactions.map((r) => ({ ...r }))
    const found = next.find((r) => r.emoji === emoji)
    if (active) {
      if (found) {
        found.count += 1
        found.mine = true
      } else {
        next.push({ emoji, count: 1, mine: true })
      }
    } else if (found) {
      found.count -= 1
      found.mine = false
    }
    return next.filter((r) => r.count > 0)
  }

  function onReactionsChanged(e: ReactionsChangedEvent) {
    if (!threads[e.conversationId]?.loaded) return
    // Zähler und „von mir“ sind für jeden anders. Darum lädt der Client die eine Nachricht neu, statt sie zu rechnen.
    debounce(
      `reactions-${e.conversationId}-${e.seq}`,
      200,
      () => void refreshMessage(e.conversationId, e.seq),
    )
  }

  /** Lädt genau eine Nachricht neu und legt sie über die vorhandene. */
  async function refreshMessage(id: string, seq: number) {
    try {
      const page = await api.chat.messages(id, { afterSeq: seq - 1, limit: 1 })
      merge(
        id,
        page.messages.filter((m) => m.seq === seq),
      )
    } catch {
      // Beim nächsten Laden stimmt es wieder.
    }
  }

  /** Hält die Vorschau in der Chat-Liste passend, wenn die letzte Nachricht geändert wurde. */
  function syncLastMessage(id: string, m: ChatMessageDto) {
    const last = summary(id)?.lastMessage
    if (!last || last.seq !== m.seq) return
    last.body = m.body
    last.isDeleted = m.isDeleted ?? false
    last.deletedByModeration = m.deletedByModeration ?? false
  }

  /** Die Antworten im geladenen Verlauf, die diese Nachricht zitieren. */
  function repliesTo(conversationId: string, messageId: string) {
    return (threads[conversationId]?.messages ?? []).filter(
      (m) => m.replyTo?.messageId === messageId,
    )
  }

  function applyDeleted(id: string, seq: number, byModeration: boolean) {
    const t = threads[id]
    const message = t?.messages.find((m) => m.seq === seq)
    // Zitate verlieren den Text sofort. Sonst stünde gelöschter Text in Antworten, bis jemand neu lädt.
    if (message?.attachment) {
      forgetAttachment(id, seq)
      message.attachment = null
    }
    if (message)
      for (const reply of repliesTo(id, message.id)) {
        reply.replyTo!.isDeleted = true
        reply.replyTo!.text = ''
      }
    if (message) {
      message.body = ''
      message.isDeleted = true
      message.deletedByModeration = byModeration
      message.reactions = []
    }
    const last = summary(id)?.lastMessage
    if (last?.seq === seq) {
      last.body = ''
      last.isDeleted = true
      last.deletedByModeration = byModeration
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
      attachmentKind: m.attachment?.kind ?? null,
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
      } else if (mine || e.seq !== t.lastSeq + 1 || e.replyToMessageId || e.hasAttachment) {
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
    // Die Art der Datei steht nicht im Ereignis. Ist der Verlauf geöffnet, hat das Nachladen sie schon geholt, sonst
    // lädt die Liste kurz danach neu und korrigiert die Vorschau.
    const knownKind = t?.messages.find((m) => m.seq === e.seq)?.attachment?.kind ?? null
    if (e.hasAttachment && !knownKind) debounce('list', LIST_DEBOUNCE_MS, () => void loadList())
    c.lastMessage = {
      seq: e.seq,
      body: e.body,
      senderId: e.senderId,
      senderName: e.senderName,
      isMine: mine,
      senderBlockedByMe: blocked,
      createdAt: e.createdAt,
      status: mine ? 'Sent' : null,
      attachmentKind: e.hasAttachment ? (knownKind ?? 'File') : null,
    }
    c.activityAt = e.createdAt
    // Wie auf dem Server: Eine neue Nachricht holt einen Chat aus dem Archiv, wenn er nicht stumm ist und der Absender nicht
    // blockiert ist. Wer selbst schreibt, bekommt ihn ebenfalls zurück. Das Ereignis „ListChanged“ bestätigt es.
    if (c.isArchived && (mine || (!c.isMuted && !blocked))) c.isArchived = false
    const watching = openId.value === e.conversationId && visible.value && atBottom.value
    if (!mine && !blocked && !watching) c.unreadCount += 1
    sortList()

    if (!mine) {
      // Die Nachricht ist angekommen. Wer sie gerade sieht, hat sie auch gelesen.
      void connection?.delivered(e.conversationId, e.seq)
      if (watching) markRead(e.conversationId)
    }
  }

  function onMessageEdited(e: MessageEditedEvent) {
    const message = threads[e.conversationId]?.messages.find((m) => m.seq === e.seq)
    if (message && !message.isDeleted) {
      message.body = e.body
      message.editedAt = e.editedAt
    }
    // Zitate der Nachricht in Antworten zeigen den neuen Text, nicht den überholten.
    for (const reply of repliesTo(e.conversationId, e.messageId))
      if (!reply.replyTo!.senderBlockedByMe) reply.replyTo!.text = quoteText(e.body)
    const last = summary(e.conversationId)?.lastMessage
    if (last?.seq === e.seq && !last.isDeleted) last.body = e.body
  }

  function onMessageDeleted(e: MessageDeletedEvent) {
    applyDeleted(e.conversationId, e.seq, e.byModeration)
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

  /**
   * Lädt den Stand der eigenen Nachrichten in allen geöffneten Verläufen neu. Nötig, wenn jemand Lesebestätigungen
   * abschaltet oder einschaltet: Haken und „Gelesen von n“ ändern sich dann auch bei schon angezeigten Nachrichten.
   */
  async function refreshAllStatuses() {
    await loadList()
    for (const [id, t] of Object.entries(threads)) {
      if (!t.loaded) continue
      let after = (t.messages.find((m) => m.isMine)?.seq ?? 0) - 1
      if (after < 0) continue
      try {
        for (let pages = 0; pages < 5; pages++) {
          const page = await api.chat.messages(id, { afterSeq: after, limit: 100 })
          merge(id, page.messages)
          if (page.messages.length < 100) break
          after = page.messages[page.messages.length - 1]!.seq
        }
      } catch {
        // Der nächste Abruf holt den Stand nach.
      }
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
    // Wer keine Tippanzeige sendet, meldet auch nichts. Der Server prüft es zusätzlich.
    if (!useSettingsStore().settings.sendTyping) return
    const now = Date.now()
    if (now - (lastTypingSent.get(id) ?? 0) < TYPING_SEND_EVERY_MS) return
    lastTypingSent.set(id, now)
    void connection?.typing(id)
  }

  // --- Rückmeldung zu Aktionen in der Chat-Liste ------------------------------------------------------------
  // Sie liegt im Store und nicht an der Zeile: Archiviert man einen Chat, verschwindet seine Zeile sofort aus der Liste,
  // und eine Meldung, die die Zeile erst nach der Antwort des Servers senden wollte, käme nie an.
  const listNotice = ref<{ id: number; message: string; undo?: () => void } | null>(null)
  const listActionError = ref<string | null>(null)
  let noticeCounter = 0

  function announce(message: string, undo?: () => void) {
    listActionError.value = null
    listNotice.value = { id: ++noticeCounter, message, undo }
  }

  function reportListError(message: string) {
    listNotice.value = null
    listActionError.value = message
  }

  function dismissListNotice() {
    listNotice.value = null
  }

  /** Die Höchstzahl angehefteter Chats. Muss zu `ConversationMember.MaxPinned` der API passen, der Server entscheidet. */
  const MAX_PINNED = 3

  /**
   * Legt in das Archiv oder holt zurück. Die Anzeige wechselt sofort und kehrt zurück, wenn der Server ablehnt.
   * Archivieren löst eine Anheftung, wie auf dem Server.
   */
  async function setArchived(id: string, archived: boolean) {
    const c = summary(id)
    if (!c) return
    const before = { isArchived: c.isArchived ?? false, pinnedAt: c.pinnedAt ?? null }
    c.isArchived = archived
    if (archived) c.pinnedAt = null
    try {
      await api.chat.archive(id, archived)
    } catch (e) {
      c.isArchived = before.isArchived
      c.pinnedAt = before.pinnedAt
      throw e
    }
  }

  /** Heftet an oder löst. Ein angehefteter Chat kommt aus dem Archiv zurück. */
  async function setPinned(id: string, pinned: boolean) {
    const c = summary(id)
    if (!c) return
    const before = { isArchived: c.isArchived ?? false, pinnedAt: c.pinnedAt ?? null }
    if (pinned) {
      c.pinnedAt = before.pinnedAt ?? new Date().toISOString().replace('Z', '')
      c.isArchived = false
    } else {
      c.pinnedAt = null
    }
    try {
      await api.chat.pin(id, pinned)
    } catch (e) {
      c.isArchived = before.isArchived
      c.pinnedAt = before.pinnedAt
      throw e
    }
  }

  /** Markiert eine Unterhaltung als gelesen, ohne sie zu öffnen (Menü der Chat-Liste). */
  async function markConversationRead(id: string) {
    const c = summary(id)
    const seq = c?.lastMessage?.seq
    if (!c || !seq || c.unreadCount === 0) return
    const before = { unread: c.unreadCount, read: c.lastReadSeq }
    c.unreadCount = 0
    c.lastReadSeq = Math.max(c.lastReadSeq, seq)
    try {
      await api.chat.read(id, seq)
    } catch (e) {
      c.unreadCount = before.unread
      c.lastReadSeq = before.read
      throw e
    }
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
    listNotice.value = null
    listActionError.value = null
    listLoaded.value = false
    listError.value = null
    openId.value = null
    lostAccessTo.value = null
    blockedIds.value = new Set()
    clearDrafts()
    clearRecentSearches()
    useSettingsStore().reset()
    clearMediaCache()
    for (const controller of uploads.values()) controller.abort()
    uploads.clear()
    void disconnect()
  }

  return {
    refreshAllStatuses,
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
    pinned,
    regular,
    archived,
    MAX_PINNED,
    listNotice,
    listActionError,
    announce,
    reportListError,
    dismissListNotice,
    setArchived,
    setPinned,
    markConversationRead,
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
    editMessage,
    deleteMessage,
    toggleReaction,
    sendAttachment,
    cancelUpload,
    setVisible,
    markRead,
    typing,
    setMuted,
    setAtBottom,
    firstUnreadSeq,
    reset,
  }
})
