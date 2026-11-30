import type { ChatMessageDto, ReplyPreview } from '@weeoo/models'
import { dateFormat } from '@weeoo/i18n'
import { t } from '@/i18n'
import { parseUtc } from '@/lib/time'

// Die Formate folgen der gewählten Sprache und werden bei jedem Aufruf neu geholt (gleiche Formate sind zwischengespeichert).
const clock = () => dateFormat({ hour: '2-digit', minute: '2-digit' })
const weekday = () => dateFormat({ weekday: 'short' })
const shortDate = () => dateFormat({ day: '2-digit', month: '2-digit', year: '2-digit' })
const longDate = () => dateFormat({ day: 'numeric', month: 'long' })
const longDateYear = () => dateFormat({ day: 'numeric', month: 'long', year: 'numeric' })

const startOfDay = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime()
const DAY_MS = 24 * 60 * 60 * 1000

/** „09:41“. */
export function formatClock(iso: string): string {
  return clock().format(parseUtc(iso))
}

/** Zeit in der Chat-Liste: heute die Uhrzeit, gestern „Gestern“, diese Woche der Wochentag, sonst das Datum. */
export function formatListTime(iso: string, now: Date = new Date()): string {
  const date = parseUtc(iso)
  const days = Math.round((startOfDay(now) - startOfDay(date)) / DAY_MS)
  if (days <= 0) return clock().format(date)
  if (days === 1) return t('time.yesterday')
  if (days < 7) return weekday().format(date).replace('.', '')
  return shortDate().format(date)
}

/** Trenner im Verlauf: „Heute“, „Gestern“, „25. November“, bei anderem Jahr mit Jahr. */
export function formatDayLabel(iso: string, now: Date = new Date()): string {
  const date = parseUtc(iso)
  const days = Math.round((startOfDay(now) - startOfDay(date)) / DAY_MS)
  if (days === 0) return t('time.today')
  if (days === 1) return t('time.yesterday')
  return date.getFullYear() === now.getFullYear()
    ? longDate().format(date)
    : longDateYear().format(date)
}

export const sameDay = (a: string, b: string) => startOfDay(parseUtc(a)) === startOfDay(parseUtc(b))

/**
 * So lange nach dem Senden lässt sich eine eigene Nachricht bearbeiten. Muss zu `Messaging:EditWindowMinutes` der API
 * passen (Standard 15). Der Server entscheidet, das Frontend blendet den Eintrag nur rechtzeitig aus.
 */
export const EDIT_WINDOW_MINUTES = 15

/** Wie viele ganze Minuten das Bearbeitungsfenster noch offen ist, aufgerundet. 0 heißt: geschlossen. */
export function editMinutesLeft(createdAt: string, now: Date = new Date()): number {
  const left = EDIT_WINDOW_MINUTES * 60_000 - (now.getTime() - parseUtc(createdAt).getTime())
  return left > 0 ? Math.ceil(left / 60_000) : 0
}

/** Kurze Vorschau für die Chat-Liste: ein Zeilenumbruch wird zum Leerzeichen, Langes wird gekürzt. */
export function previewOf(body: string, max = 80): string {
  const flat = body.replace(/\s+/g, ' ').trim()
  return flat.length > max ? `${flat.slice(0, max - 1)}…` : flat
}

// --- Verlauf aufbereiten --------------------------------------------------------------------------------------

export interface LocalMessage {
  /** Entspricht der clientMessageId. */
  id: string
  body: string
  createdAt: string
  state: 'pending' | 'failed'
  error?: string
  /** Die Nachricht, auf die geantwortet wird. Wird beim Wiederholen mit derselben ID erneut gesendet. */
  replyToMessageId?: string
  /** Zitat für die vorläufige Anzeige, bis der Server das echte liefert. */
  replyTo?: ReplyPreview
  /** Eine Nachricht mit Datei. `file` bleibt im Speicher, damit „Erneut senden“ sie nicht noch einmal wählen lässt. */
  attachment?: {
    name: string
    size: number
    kind: 'Image' | 'File'
    /** Adresse der gewählten Datei für die Vorschau, solange sie hochgeladen wird. */
    previewUrl?: string
  }
  file?: File
  /** Fortschritt des Uploads in Prozent. */
  progress?: number
  /** Ein Fehler, den ein erneuter Versuch beheben kann (Verbindung). Bei „zu groß“ oder „nicht erlaubt“ nicht. */
  retryable?: boolean
}

/** Der Text eines Zitats: einzeilig und gekürzt, wie der Server ihn liefert. */
export function quoteText(body: string, max = 140): string {
  const flat = body.replace(/\s+/g, ' ').trim()
  return flat.length > max ? `${flat.slice(0, max - 1)}…` : flat
}

/** Das Zitat für eine Antwort auf diese Nachricht, in der Form, die auch der Server liefert. */
export function quoteOf(message: ChatMessageDto): ReplyPreview {
  // Ohne Text zitiert eine Nachricht mit Datei diese, wie es auch der Server tut.
  const fallback =
    message.attachment?.kind === 'Image' ? t('file.photo') : (message.attachment?.fileName ?? '')
  return {
    messageId: message.id,
    seq: message.seq,
    senderId: message.senderId,
    senderName: message.senderName,
    text: quoteText(message.body) || fallback,
    isDeleted: false,
    unavailable: false,
    senderBlockedByMe: false,
  }
}

export type TimelineItem =
  | { kind: 'day'; key: string; label: string }
  | { kind: 'unread'; key: string }
  | {
      kind: 'message'
      key: string
      message: ChatMessageDto
      /** Name zeigen: erste Nachricht einer Gruppe von Nachrichten derselben Person. */
      showName: boolean
      /** Avatar zeigen: letzte Nachricht der Gruppe. */
      showAvatar: boolean
    }
  | { kind: 'local'; key: string; message: LocalMessage }

/** Nachrichten derselben Person in kurzem Abstand gehören zusammen (weniger Wiederholung von Name und Avatar). */
const GROUP_GAP_MS = 5 * 60 * 1000

/**
 * Macht aus Nachrichten die Darstellung: Datumstrenner, „Neue Nachrichten“-Trenner vor der ersten ungelesenen
 * Nachricht und Gruppierung. Eigene, noch nicht bestätigte Nachrichten kommen ans Ende.
 */
export function buildTimeline(
  messages: ChatMessageDto[],
  pending: LocalMessage[],
  firstUnreadSeq: number | null,
  now: Date = new Date(),
): TimelineItem[] {
  const items: TimelineItem[] = []
  let previous: ChatMessageDto | null = null
  let lastDay: string | null = null

  messages.forEach((message, index) => {
    if (lastDay === null || !sameDay(lastDay, message.createdAt)) {
      items.push({
        kind: 'day',
        key: `day-${message.createdAt}`,
        label: formatDayLabel(message.createdAt, now),
      })
      lastDay = message.createdAt
      previous = null
    }
    if (firstUnreadSeq !== null && message.seq === firstUnreadSeq) {
      items.push({ kind: 'unread', key: 'unread' })
      previous = null
    }

    const next = messages[index + 1]
    const joinsPrevious = previous !== null && belongTogether(previous, message)
    const joinsNext =
      next !== undefined &&
      belongTogether(message, next) &&
      sameDay(message.createdAt, next.createdAt)
    items.push({
      kind: 'message',
      key: message.id,
      message,
      showName: !joinsPrevious && !message.isMine,
      showAvatar: !joinsNext && !message.isMine,
    })
    previous = message
  })

  for (const message of pending) items.push({ kind: 'local', key: message.id, message })
  return items
}

function belongTogether(a: ChatMessageDto, b: ChatMessageDto): boolean {
  return (
    a.senderId === b.senderId &&
    !a.senderBlockedByMe &&
    !b.senderBlockedByMe &&
    parseUtc(b.createdAt).getTime() - parseUtc(a.createdAt).getTime() < GROUP_GAP_MS
  )
}

/** Erste ungelesene Nachricht eines anderen oberhalb des Lesezeigers, sonst null. */
export function firstUnread(messages: ChatMessageDto[], readSeq: number): number | null {
  return messages.find((m) => !m.isMine && m.seq > readSeq)?.seq ?? null
}
