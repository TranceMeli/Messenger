/** Gemeinsame Datentypen zwischen Frontend und API. Spiegeln die DTOs aus `Messenger.Application`. */

export type DevicePlatform = 'Web' | 'Desktop' | 'Android' | 'Ios'

export interface User {
  id: string
  email: string
  displayName: string
  /** Gehört zum Moderationsteam der ganzen App (ADR-010). */
  isAppModerator?: boolean
}

/** Antwort der Registrierung, wenn die E-Mail-Adresse erst bestätigt werden muss: noch keine Sitzung. */
export interface RegistrationPending {
  confirmationRequired: true
  email: string
}

/** Eine Mail im lokalen Postfach der Entwicklung (ADR-010). */
export interface LocalMail {
  id: string
  to: string
  subject: string
  body: string
  kind: 'ConfirmEmail' | 'ResetPassword'
  createdAt: string
}

export interface AuthResponse {
  accessToken: string
  /** Lebensdauer des Access Tokens in Sekunden. */
  expiresIn: number
  user: User
  deviceId: string
  /** Nur bei nativen Clients. Das Web nutzt den HttpOnly-Cookie und bekommt hier nie einen Wert. */
  refreshToken?: string | null
}

export interface RegisterRequest {
  email: string
  password: string
  displayName: string
  platform: DevicePlatform
  deviceIdentifier: string
  deviceName?: string
}

export interface LoginRequest {
  email: string
  password: string
  platform: DevicePlatform
  deviceIdentifier: string
  deviceName?: string
}

export interface Profile {
  userId: string
  email: string
  displayName: string
  bio: string | null
  avatarUrl: string | null
  language: string
  timeZone: string
  showBio: boolean
  showLanguageAndTimeZone: boolean
  showLastSeen: boolean
}

export type UpdateProfileRequest = Pick<
  Profile,
  | 'displayName'
  | 'bio'
  | 'language'
  | 'timeZone'
  | 'showBio'
  | 'showLanguageAndTimeZone'
  | 'showLastSeen'
>

export interface Device {
  id: string
  platform: string
  name: string
  createdAt: string
  lastSeenAt: string
  isCurrent: boolean
}

// --- Matching ---------------------------------------------------------------

export interface InterestItem {
  id: number
  key: string
  name: string
}

export interface InterestCategory {
  id: number
  key: string
  name: string
  interests: InterestItem[]
}

export type SuggestionOutcome =
  'Created' | 'Supported' | 'Approved' | 'AlreadyExists' | 'AlreadyPending'

export interface SuggestInterestResult {
  outcome: SuggestionOutcome
  interest: InterestItem
}

/** Ein eigener Vorschlag, der noch auf Freigabe wartet. Nur für die vorschlagende Person sichtbar. */
export interface SuggestedInterest {
  id: number
  categoryId: number
  name: string
}

export interface Goal {
  id: number
  key: string
  name: string
  description: string
}

export type MatchingMode =
  'Combined' | 'InterestsOnly' | 'GoalsOnly' | 'Complementary' | 'Discovery'
export type GroupSizePreference = 'Small' | 'Medium' | 'Large'
export type OpennessLevel = 'Low' | 'Medium' | 'High'
export type ConversationIntensity = 'Quiet' | 'Normal' | 'Lively'
export type ActivityTime = 'Morning' | 'Afternoon' | 'Evening' | 'Weekend'

export interface MatchingPreferences {
  mode: MatchingMode
  groupSize: GroupSizePreference
  openness: OpennessLevel
  intensity: ConversationIntensity
  activityTimes: ActivityTime[]
  allowAssignments: boolean
}

export interface MatchingProfile {
  interestIds: number[]
  goalIds: number[]
  preferences: MatchingPreferences
  onboardingCompleted: boolean
}

export type MatchingState = 'NeedsOnboarding' | 'Waiting' | 'InGroup'

export interface MatchingStatus {
  state: MatchingState
  /** Seit wann der Nutzer wartet (UTC, ohne Zeitzonen-Suffix). */
  waitingSince: string | null
  /** Wann der Matching-Job zuletzt gelaufen ist. `null`, wenn seit dem Serverstart noch kein Lauf stattfand. */
  lastCheckedAt: string | null
  groupCount: number
}

export interface MatchReason {
  /** z. B. `shared_interests`. Das Frontend macht daraus einen Satz. */
  code: string
  items: string[]
}

export type GroupTopic =
  'General' | 'Technology' | 'Creativity' | 'Gaming' | 'Learning' | 'Leisure' | 'Projects' | 'Sport'

export interface GroupSummary {
  id: string
  name: string
  topic: GroupTopic
  status: string
  memberCount: number
  role: 'Member' | 'Moderator' | 'Admin'
  isMuted: boolean
  /** Die Gruppe ist klein geworden und wird beim Matching zuerst aufgefüllt. */
  seeksMembers: boolean
  joinedAt: string
  interests: string[]
  reasons: MatchReason[]
}

export type GroupRole = 'Member' | 'Moderator' | 'Admin'

export interface GroupMember {
  userId: string
  displayName: string
  role: GroupRole
  joinedAt: string
  isMe: boolean
  /** Nur gesetzt, wenn das Mitglied es freigegeben hat. */
  bio: string | null
  language: string | null
  timeZone: string | null
  /** Nur gesetzt, wenn das Mitglied „Zuletzt online“ freigegeben hat. Auf den Tag genau (UTC-Mitternacht). */
  lastSeenDay?: string | null
}

export interface GroupDetail {
  id: string
  name: string
  description: string | null
  topic: GroupTopic
  memberCount: number
  seeksMembers: boolean
  createdAt: string
  interests: string[]
  myRole: GroupRole
  /** Anzeigehilfe. Die Prüfung der Rechte passiert immer auf dem Server. */
  permissions: string[]
  members: GroupMember[]
}

export type ReportReason = 'Spam' | 'Harassment' | 'HateSpeech' | 'InappropriateContent' | 'Other'

export interface BlockedUser {
  userId: string
  displayName: string
  blockedAt: string
}

export type ModerationDecision = 'Warn' | 'Remove' | 'Dismiss'

export interface ModerationReport {
  id: string
  reportedUserId: string
  reportedName: string
  /** Leer, wenn die gemeldete Person nicht mehr in der Gruppe ist. */
  reportedRole: GroupRole | null
  reporterName: string
  reason: ReportReason
  details: string | null
  status: 'Open' | 'Reviewed' | 'Closed'
  createdAt: string
  /** Ob der Anfragende verwarnen oder entfernen darf. Abweisen geht bei offenen Meldungen immer. */
  canAct: boolean
  /** Bei Meldungen zu einer Nachricht: der Text zum Meldezeitpunkt (Kopie). */
  messageText: string | null
  messageSentAt: string | null
  /** „Group“ oder „Direct“. Private Nachrichten teilt die meldende Person bewusst mit der Moderation. */
  messageSource: 'Group' | 'Direct' | null
}

/** Eine Meldung in der Warteschlange der App-Moderation: wie `ModerationReport`, dazu die Gruppe. */
export interface AppReport extends ModerationReport {
  groupId: string
  groupName: string
}

/** Hinweis für die betroffene Person: bewusst ohne Melder, Text und interne Notiz. */
export interface ModerationNotice {
  id: string
  type: 'Warning' | 'Removal'
  groupName: string
  createdAt: string
}

/** RFC-7807-Antwort der API (ProblemDetails), inklusive optionaler Feldfehler. */
export interface ApiProblem {
  status?: number
  title?: string
  code?: string
  errors?: Record<string, string[]>
}

// --- Chat ---------------------------------------------------------------------------------------------

export type MessageStatus = 'Sent' | 'Delivered' | 'Read'

/** Eine Nachricht, wie der Server sie liefert. Die Statusfelder gibt es nur bei eigenen Nachrichten. */
export interface ChatMessageDto {
  id: string
  conversationId: string
  seq: number
  senderId: string
  senderName: string
  body: string
  createdAt: string
  isMine: boolean
  /** Der Absender steht auf meiner Blockliste. Die Oberfläche klappt die Nachricht dann ein. */
  senderBlockedByMe: boolean
  /** Nur bei eigenen Nachrichten. */
  clientMessageId: string | null
  status: MessageStatus | null
  readCount: number | null
  recipientCount: number | null
  /** Wann der Absender den Text zuletzt geändert hat. */
  editedAt?: string | null
  /** Für alle gelöscht. `body` ist dann leer, die Oberfläche zeigt einen Platzhalter. */
  isDeleted?: boolean
  /** Von der Moderation gelöscht statt vom Absender. */
  deletedByModeration?: boolean
  /** Das Zitat, wenn diese Nachricht eine Antwort ist. */
  replyTo?: ReplyPreview | null
  /** Zähler je Emoji in fester Reihenfolge. */
  reactions?: Reaction[]
  /** Die Datei dieser Nachricht. Höchstens eine. Laden lässt sie sich nur mit Anmeldung (siehe `api.chat.attachment`). */
  attachment?: Attachment | null
}

export interface Attachment {
  fileName: string
  contentType: string
  /** „Image“ wird mit Vorschau angezeigt, „File“ zum Herunterladen angeboten. */
  kind: 'Image' | 'File'
  sizeBytes: number
  width: number | null
  height: number | null
  hasThumbnail: boolean
}

/**
 * Zitat einer Antwort. Bei `unavailable` (Original liegt vor dem Beitritt) und bei blockierten Absendern fehlt der Text,
 * damit ein Zitat nichts verrät, was man nicht sehen darf.
 */
export interface ReplyPreview {
  messageId: string
  seq: number
  senderId: string
  senderName: string
  text: string
  isDeleted: boolean
  unavailable: boolean
  senderBlockedByMe: boolean
}

export interface Reaction {
  emoji: string
  count: number
  mine: boolean
}

export interface ReactionDetail {
  emoji: string
  people: { userId: string; displayName: string }[]
}

export interface MessagePage {
  messages: ChatMessageDto[]
  hasMore: boolean
  lastSeq: number
}

export interface LastMessage {
  seq: number
  body: string
  senderId: string
  senderName: string
  isMine: boolean
  senderBlockedByMe: boolean
  createdAt: string
  status: MessageStatus | null
  isDeleted?: boolean
  deletedByModeration?: boolean
  /** „Image“ oder „File“, wenn die letzte Nachricht eine Datei hat. */
  attachmentKind?: 'Image' | 'File' | null
}

export interface ConversationSummary {
  id: string
  type: 'Group' | 'Direct'
  title: string
  groupId: string | null
  otherUserId: string | null
  topic: GroupTopic | null
  lastMessage: LastMessage | null
  unreadCount: number
  isMuted: boolean
  canWrite: boolean
  isQuiet: boolean
  activityAt: string
  /** Bis wohin ich gelesen habe. Davon hängt der „Neue Nachrichten“-Trenner ab. */
  lastReadSeq: number
  /** Nur privat: Name einer gemeinsamen Gruppe („Ihr kennt euch aus …“). */
  sharedGroupName: string | null
  /** Moderator oder Admin im Gruppenchat: darf Nachrichten niedrigerer Rollen löschen. Der Server prüft zusätzlich. */
  canDeleteForOthers?: boolean
  /** Im Archiv des Nutzers. Gilt nur für ihn. */
  isArchived?: boolean
  /** Angeheftet seit (UTC). Angeheftete stehen oben, die früher angehefteten zuerst. */
  pinnedAt?: string | null
}

export interface ConversationList {
  conversations: ConversationSummary[]
  totalUnread: number
}

export interface ReceiptPerson {
  userId: string
  displayName: string
}

export interface MessageReceipts {
  seq: number
  readBy: ReceiptPerson[]
  deliveredOnly: ReceiptPerson[]
  pendingCount: number
}

// --- Echtzeit-Ereignisse (neutral, für alle Empfänger gleich) --------------------------------------------

export interface MessageCreatedEvent {
  conversationId: string
  messageId: string
  seq: number
  senderId: string
  senderName: string
  body: string
  createdAt: string
  /** Gesetzt bei Antworten. Das Zitat kommt über REST, weil es von Blockaden und Beitritt abhängt. */
  replyToMessageId?: string | null
  /** Die Nachricht hat eine Datei. Sie kommt, wie das Zitat, über REST. */
  hasAttachment?: boolean
}

export interface ReactionsChangedEvent {
  conversationId: string
  messageId: string
  seq: number
}

export interface MessageEditedEvent {
  conversationId: string
  messageId: string
  seq: number
  body: string
  editedAt: string
}

export interface MessageDeletedEvent {
  conversationId: string
  messageId: string
  seq: number
  byModeration: boolean
}

export interface StatusChangedEvent {
  conversationId: string
  readerId: string
  deliveredSeq: number
  readSeq: number
}

export interface TypingEvent {
  conversationId: string
  userId: string
  displayName: string
}

export type ConversationChangeReason = 'Joined' | 'Revoked' | 'MembersChanged' | 'WritingChanged'

export interface ConversationChangedEvent {
  conversationId: string | null
  groupId: string | null
  reason: ConversationChangeReason
}

/** Ein Stück des Suchauszugs. `match` markiert, was zum Suchbegriff passt. */
export interface SnippetPart {
  text: string
  match: boolean
}

export type SearchScope = 'all' | 'groups' | 'direct'

export interface ChatHit {
  conversationId: string
  type: 'Group' | 'Direct'
  title: string
  topic: string | null
  groupId: string | null
  isArchived: boolean
}

export interface MessageHit {
  conversationId: string
  conversationType: 'Group' | 'Direct'
  conversationTitle: string
  seq: number
  messageId: string
  senderId: string
  senderName: string
  isMine: boolean
  createdAt: string
  snippet: SnippetPart[]
  /** Gesetzt, wenn die Nachricht eine Datei hat. Der Dateiname zählt zur Suche. */
  attachmentFileName: string | null
  isArchived: boolean
}

export interface SearchResult {
  query: string
  chats: ChatHit[]
  messages: MessageHit[]
  /** Es gibt weitere Treffer, als hier stehen. Ein genauerer Suchbegriff hilft. */
  hasMore: boolean
}

/** Persönliche Datenschutz-Einstellungen. Vorgabe für alles ist „an“. */
export interface UserSettings {
  /** Andere sehen, dass ich gelesen habe. Abgeschaltet sehe ich auch bei meinen Nachrichten nicht, wer gelesen hat. */
  sendReadReceipts: boolean
  /** Andere sehen „schreibt …“. Abgeschaltet sehe ich auch fremdes Tippen nicht. */
  sendTyping: boolean
}

/** Ob der Server Mitteilungen kann und der öffentliche Schlüssel, mit dem der Browser sein Abonnement anlegt. */
export interface PushConfig {
  enabled: boolean
  publicKey: string | null
}

/** Das Abonnement eines Browsers, wie `PushSubscription.toJSON()` es liefert. */
export interface PushSubscriptionBody {
  endpoint: string
  keys: { p256dh: string; auth: string }
}
