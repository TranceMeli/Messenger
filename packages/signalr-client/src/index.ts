import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import type {
  ConversationChangedEvent,
  MessageCreatedEvent,
  MessageDeletedEvent,
  MessageEditedEvent,
  ReactionsChangedEvent,
  StatusChangedEvent,
  TypingEvent,
} from '@weeoo/models'

export type ConnectionState = 'disconnected' | 'connecting' | 'connected' | 'reconnecting'

/** Was der Chat vom Server erfährt. Die Ereignisse sind neutral, persönliche Angaben leitet der Client selbst ab. */
export interface ChatHandlers {
  onMessageCreated(event: MessageCreatedEvent): void
  onMessageEdited(event: MessageEditedEvent): void
  onMessageDeleted(event: MessageDeletedEvent): void
  onReactionsChanged(event: ReactionsChangedEvent): void
  onStatusChanged(event: StatusChangedEvent): void
  onTyping(event: TypingEvent): void
  onConversationChanged(event: ConversationChangedEvent): void
  /** Die Verbindung steht (wieder). Der Client lädt dann nach, was er verpasst hat. */
  onConnected(wasReconnect: boolean): void
  onStateChanged(state: ConnectionState): void
}

export interface ChatConnection {
  start(): Promise<void>
  stop(): Promise<void>
  /** Meldet, dass der Nutzer tippt. Der Server begrenzt und prüft, Fehler sind hier bedeutungslos. */
  typing(conversationId: string): Promise<void>
  delivered(conversationId: string, upToSeq: number): Promise<void>
  readonly state: ConnectionState
}

export interface ChatConnectionOptions {
  /** Liefert bei jedem Verbinden das aktuelle Token, damit nach Ablauf mit einem frischen verbunden wird. */
  getAccessToken(): string | null | Promise<string | null>
  baseUrl?: string
  handlers: ChatHandlers
  /** Wartezeiten vor den Wiederholungen, in Millisekunden. Danach gibt der Client auf und versucht es später neu. */
  retryDelaysMs?: number[]
}

const DEFAULT_RETRY_MS = [0, 1000, 2000, 5000, 10_000, 15_000, 30_000]

/**
 * Verbindung zum Chat-Hub. Der Hub ist nicht die Datenquelle: Er meldet nur Änderungen, gespeichert und abgefragt wird
 * über REST. Verbindungsabbrüche sind normal. Der Client verbindet sich neu und holt Verpasstes über REST nach.
 */
export function createChatConnection(options: ChatConnectionOptions): ChatConnection {
  const { handlers } = options
  let state: ConnectionState = 'disconnected'
  let everConnected = false
  let stopped = false
  let retryTimer: ReturnType<typeof setTimeout> | undefined

  const connection: HubConnection = new HubConnectionBuilder()
    .withUrl(`${options.baseUrl ?? ''}/hubs/chat`, {
      // Das Token wird bei jedem (Wieder-)Verbinden neu gelesen. Der Server trennt mit Ablauf des Tokens.
      accessTokenFactory: async () => (await options.getAccessToken()) ?? '',
    })
    .withAutomaticReconnect(options.retryDelaysMs ?? DEFAULT_RETRY_MS)
    .configureLogging(LogLevel.Warning)
    .build()

  function setState(next: ConnectionState) {
    if (state === next) return
    state = next
    handlers.onStateChanged(next)
  }

  connection.on('MessageCreated', (e: MessageCreatedEvent) => handlers.onMessageCreated(e))
  connection.on('MessageEdited', (e: MessageEditedEvent) => handlers.onMessageEdited(e))
  connection.on('MessageDeleted', (e: MessageDeletedEvent) => handlers.onMessageDeleted(e))
  connection.on('ReactionsChanged', (e: ReactionsChangedEvent) => handlers.onReactionsChanged(e))
  connection.on('StatusChanged', (e: StatusChangedEvent) => handlers.onStatusChanged(e))
  connection.on('Typing', (e: TypingEvent) => handlers.onTyping(e))
  connection.on('ConversationChanged', (e: ConversationChangedEvent) =>
    handlers.onConversationChanged(e),
  )

  connection.onreconnecting(() => setState('reconnecting'))
  connection.onreconnected(() => {
    setState('connected')
    handlers.onConnected(true)
  })
  connection.onclose(() => {
    setState('disconnected')
    // Die eingebaute Wiederholung hat aufgegeben (etwa weil das Token abgelaufen war). Wir versuchen es später erneut.
    scheduleRestart()
  })

  async function connect() {
    if (stopped) return
    setState(everConnected ? 'reconnecting' : 'connecting')
    try {
      await connection.start()
      setState('connected')
      const wasReconnect = everConnected
      everConnected = true
      handlers.onConnected(wasReconnect)
    } catch {
      setState('disconnected')
      scheduleRestart()
    }
  }

  function scheduleRestart() {
    if (stopped) return
    clearTimeout(retryTimer)
    retryTimer = setTimeout(() => void connect(), 5000)
  }

  return {
    async start() {
      stopped = false
      if (connection.state === HubConnectionState.Disconnected) await connect()
    },
    async stop() {
      stopped = true
      clearTimeout(retryTimer)
      await connection.stop()
      setState('disconnected')
    },
    async typing(conversationId) {
      if (connection.state !== HubConnectionState.Connected) return
      try {
        await connection.invoke('Typing', conversationId)
      } catch {
        // Ein verlorener Tipp-Hinweis ist kein Fehler.
      }
    },
    async delivered(conversationId, upToSeq) {
      if (connection.state !== HubConnectionState.Connected) return
      try {
        await connection.invoke('MarkDelivered', conversationId, upToSeq)
      } catch {
        // Die Zustellung wird beim nächsten Abruf des Verlaufs nachgeholt.
      }
    },
    get state() {
      return state
    },
  }
}
