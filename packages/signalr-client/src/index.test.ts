import { beforeEach, describe, expect, it, vi } from 'vitest'

// Ein falscher Hub: Er merkt sich Handler und lässt den Test Ereignisse und Verbindungszustände auslösen.
const hub = vi.hoisted(() => {
  const handlers = new Map<string, (payload: unknown) => void>()
  const lifecycle: { reconnecting?: () => void; reconnected?: () => void; closed?: () => void } = {}
  return {
    handlers,
    lifecycle,
    state: 'Disconnected' as string,
    start: vi.fn(),
    stop: vi.fn(),
    invoke: vi.fn(),
    urlOptions: undefined as { accessTokenFactory?: () => Promise<string> } | undefined,
    retryDelays: undefined as number[] | undefined,
  }
})

vi.mock('@microsoft/signalr', () => ({
  HubConnectionState: { Disconnected: 'Disconnected', Connected: 'Connected' },
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    withUrl(_url: string, options: { accessTokenFactory?: () => Promise<string> }) {
      hub.urlOptions = options
      return this
    }
    withAutomaticReconnect(delays: number[]) {
      hub.retryDelays = delays
      return this
    }
    configureLogging() {
      return this
    }
    build() {
      return {
        get state() {
          return hub.state
        },
        on: (name: string, fn: (payload: unknown) => void) => hub.handlers.set(name, fn),
        onreconnecting: (fn: () => void) => (hub.lifecycle.reconnecting = fn),
        onreconnected: (fn: () => void) => (hub.lifecycle.reconnected = fn),
        onclose: (fn: () => void) => (hub.lifecycle.closed = fn),
        start: hub.start,
        stop: hub.stop,
        invoke: hub.invoke,
      }
    }
  },
}))

import { createChatConnection, type ChatHandlers } from './index'

const handlers = (): ChatHandlers => ({
  onMessageCreated: vi.fn(),
  onStatusChanged: vi.fn(),
  onTyping: vi.fn(),
  onConversationChanged: vi.fn(),
  onMessageEdited: vi.fn(),
  onMessageDeleted: vi.fn(),
  onReactionsChanged: vi.fn(),
  onConnected: vi.fn(),
  onStateChanged: vi.fn(),
})

describe('createChatConnection', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.useRealTimers()
    hub.handlers.clear()
    hub.state = 'Disconnected'
    hub.start.mockImplementation(async () => {
      hub.state = 'Connected'
    })
    hub.stop.mockImplementation(async () => {
      hub.state = 'Disconnected'
    })
  })

  it('connects, reports the state and tells the client it is connected for the first time', async () => {
    const h = handlers()
    const connection = createChatConnection({ getAccessToken: () => 't', handlers: h })

    await connection.start()

    expect(h.onStateChanged).toHaveBeenCalledWith('connecting')
    expect(h.onStateChanged).toHaveBeenLastCalledWith('connected')
    expect(h.onConnected).toHaveBeenCalledWith(false)
    expect(connection.state).toBe('connected')
  })

  it('reads a fresh token for every connect', async () => {
    let token = 'erstes'
    createChatConnection({ getAccessToken: () => token, handlers: handlers() })

    expect(await hub.urlOptions!.accessTokenFactory!()).toBe('erstes')
    token = 'zweites'
    expect(await hub.urlOptions!.accessTokenFactory!()).toBe('zweites')
  })

  it('passes the four server events to the handlers', async () => {
    const h = handlers()
    createChatConnection({ getAccessToken: () => 't', handlers: h })

    hub.handlers.get('MessageCreated')!({ seq: 1 })
    hub.handlers.get('StatusChanged')!({ readSeq: 2 })
    hub.handlers.get('Typing')!({ userId: 'u' })
    hub.handlers.get('ConversationChanged')!({ reason: 'Joined' })

    expect(h.onMessageCreated).toHaveBeenCalledWith({ seq: 1 })
    expect(h.onStatusChanged).toHaveBeenCalledWith({ readSeq: 2 })
    expect(h.onTyping).toHaveBeenCalledWith({ userId: 'u' })
    expect(h.onConversationChanged).toHaveBeenCalledWith({ reason: 'Joined' })
  })

  it('reports reconnecting and, after a reconnect, tells the client to catch up', async () => {
    const h = handlers()
    const connection = createChatConnection({ getAccessToken: () => 't', handlers: h })
    await connection.start()

    hub.lifecycle.reconnecting!()
    expect(connection.state).toBe('reconnecting')
    hub.lifecycle.reconnected!()

    expect(connection.state).toBe('connected')
    expect(h.onConnected).toHaveBeenLastCalledWith(true)
  })

  it('tries again later when the first connect fails', async () => {
    vi.useFakeTimers()
    hub.start.mockRejectedValueOnce(new Error('offline'))
    const h = handlers()
    const connection = createChatConnection({ getAccessToken: () => 't', handlers: h })

    await connection.start()
    expect(connection.state).toBe('disconnected')

    hub.start.mockImplementation(async () => {
      hub.state = 'Connected'
    })
    await vi.advanceTimersByTimeAsync(5100)

    expect(connection.state).toBe('connected')
    expect(h.onConnected).toHaveBeenCalledTimes(1)
  })

  it('starts over after the built-in retries gave up, for example when the token expired', async () => {
    vi.useFakeTimers()
    const h = handlers()
    const connection = createChatConnection({ getAccessToken: () => 't', handlers: h })
    await connection.start()

    hub.state = 'Disconnected'
    hub.lifecycle.closed!()
    expect(connection.state).toBe('disconnected')
    await vi.advanceTimersByTimeAsync(5100)

    expect(hub.start).toHaveBeenCalledTimes(2)
    expect(h.onConnected).toHaveBeenLastCalledWith(true)
  })

  it('does not restart after stop', async () => {
    vi.useFakeTimers()
    const connection = createChatConnection({ getAccessToken: () => 't', handlers: handlers() })
    await connection.start()

    await connection.stop()
    hub.lifecycle.closed!()
    await vi.advanceTimersByTimeAsync(10_000)

    expect(hub.start).toHaveBeenCalledTimes(1)
    expect(connection.state).toBe('disconnected')
  })

  it('sends typing and delivery only while connected and swallows errors', async () => {
    const connection = createChatConnection({ getAccessToken: () => 't', handlers: handlers() })

    await connection.typing('c1')
    await connection.delivered('c1', 3)
    expect(hub.invoke).not.toHaveBeenCalled()

    await connection.start()
    await connection.typing('c1')
    await connection.delivered('c1', 3)
    expect(hub.invoke).toHaveBeenCalledWith('Typing', 'c1')
    expect(hub.invoke).toHaveBeenCalledWith('MarkDelivered', 'c1', 3)

    hub.invoke.mockRejectedValue(new Error('weg'))
    await expect(connection.typing('c1')).resolves.toBeUndefined()
    await expect(connection.delivered('c1', 4)).resolves.toBeUndefined()
  })

  it('uses the given retry delays', () => {
    createChatConnection({ getAccessToken: () => 't', handlers: handlers(), retryDelaysMs: [1, 2] })

    expect(hub.retryDelays).toEqual([1, 2])
  })
})
