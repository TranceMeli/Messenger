import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const mocks = vi.hoisted(() => ({
  config: vi.fn(),
  subscribe: vi.fn(),
  unsubscribe: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    push: { config: mocks.config, subscribe: mocks.subscribe, unsubscribe: mocks.unsubscribe },
  },
}))

import {
  browserSupportsPush,
  disablePush,
  enablePush,
  listenForNotificationClicks,
  pushStatus,
  syncPushSubscription,
  urlBase64ToBytes,
} from './push'

const PUBLIC_KEY =
  'BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM'

function fakeSubscription(endpoint = 'https://fcm.googleapis.com/fcm/send/abc') {
  return {
    endpoint,
    toJSON: () => ({ endpoint, keys: { p256dh: 'p256', auth: 'auth' } }),
    unsubscribe: vi.fn().mockResolvedValue(true),
  }
}

/** Ein Browser mit Service Worker und Push, dessen Berechtigung und Abonnement der Test bestimmt. */
function installBrowser(
  options: {
    permission?: NotificationPermission
    subscription?: ReturnType<typeof fakeSubscription> | null
    asks?: NotificationPermission
  } = {},
) {
  const state = {
    permission: options.permission ?? 'default',
    subscription: options.subscription ?? null,
  }
  const pushManager = {
    getSubscription: vi.fn(async () => state.subscription),
    subscribe: vi.fn(async () => {
      state.subscription = fakeSubscription()
      return state.subscription
    }),
  }
  const registration = { pushManager }
  const listeners: Array<(e: MessageEvent) => void> = []
  Object.defineProperty(navigator, 'serviceWorker', {
    configurable: true,
    value: {
      getRegistration: vi.fn(async () => registration),
      register: vi.fn(async () => registration),
      ready: Promise.resolve(registration),
      addEventListener: (_: string, l: (e: MessageEvent) => void) => listeners.push(l),
    },
  })
  vi.stubGlobal('Notification', {
    get permission() {
      return state.permission
    },
    requestPermission: vi.fn(async () => {
      state.permission = options.asks ?? 'granted'
      return state.permission
    }),
  })
  ;(window as unknown as { PushManager: unknown }).PushManager = class {}
  return { state, pushManager, listeners }
}

function removeBrowser() {
  Reflect.deleteProperty(navigator, 'serviceWorker')
  Reflect.deleteProperty(window, 'PushManager')
  vi.unstubAllGlobals()
}

describe('push', () => {
  beforeEach(() => {
    for (const m of Object.values(mocks)) m.mockReset()
    mocks.config.mockResolvedValue({ enabled: true, publicKey: PUBLIC_KEY })
    mocks.subscribe.mockResolvedValue(undefined)
    mocks.unsubscribe.mockResolvedValue(undefined)
  })
  afterEach(removeBrowser)

  it('wandelt den base64url-Schlüssel des Servers in Bytes um', () => {
    const bytes = urlBase64ToBytes(PUBLIC_KEY)

    expect(bytes).toHaveLength(65)
    expect(bytes[0]).toBe(0x04)
  })

  it('meldet „hier nicht verfügbar“, wenn der Browser kein Push kann', async () => {
    expect(browserSupportsPush()).toBe(false)

    expect(await pushStatus()).toEqual({ state: 'unavailable', reason: 'browser' })
    expect(mocks.config).not.toHaveBeenCalled()
  })

  it('meldet „hier nicht verfügbar“, wenn der Server keine Schlüssel hat', async () => {
    installBrowser()
    mocks.config.mockResolvedValue({ enabled: false, publicKey: null })

    expect(await pushStatus()).toEqual({ state: 'unavailable', reason: 'server' })
  })

  it('erkennt die vier Zustände', async () => {
    installBrowser({ permission: 'denied' })
    expect(await pushStatus()).toEqual({ state: 'blocked' })

    removeBrowser()
    installBrowser({ permission: 'default' })
    expect(await pushStatus()).toEqual({ state: 'off' })

    removeBrowser()
    installBrowser({ permission: 'granted' })
    expect(await pushStatus()).toEqual({ state: 'off' })

    removeBrowser()
    installBrowser({ permission: 'granted', subscription: fakeSubscription() })
    expect(await pushStatus()).toEqual({ state: 'on' })
  })

  it('schaltet ein: fragt um Erlaubnis, abonniert mit dem Schlüssel des Servers und meldet es an', async () => {
    const { pushManager } = installBrowser()

    expect(await enablePush()).toBe('on')

    expect(pushManager.subscribe).toHaveBeenCalledWith({
      userVisibleOnly: true,
      applicationServerKey: expect.any(Uint8Array),
    })
    expect(mocks.subscribe).toHaveBeenCalledWith({
      endpoint: 'https://fcm.googleapis.com/fcm/send/abc',
      keys: { p256dh: 'p256', auth: 'auth' },
    })
  })

  it('merkt sich, wenn der Nutzer ablehnt, und abonniert dann nichts', async () => {
    const { pushManager } = installBrowser({ asks: 'denied' })

    expect(await enablePush()).toBe('blocked')

    expect(pushManager.subscribe).not.toHaveBeenCalled()
    expect(mocks.subscribe).not.toHaveBeenCalled()
  })

  it('nimmt das Abonnement im Browser zurück, wenn der Server es nicht annimmt', async () => {
    const { state } = installBrowser()
    mocks.subscribe.mockRejectedValue(new Error('kaputt'))

    await expect(enablePush()).rejects.toThrow('kaputt')

    expect(state.subscription!.unsubscribe).toHaveBeenCalled()
  })

  it('schaltet aus: kündigt im Browser und beim Server', async () => {
    const sub = fakeSubscription()
    installBrowser({ permission: 'granted', subscription: sub })

    await disablePush()

    expect(sub.unsubscribe).toHaveBeenCalled()
    expect(mocks.unsubscribe).toHaveBeenCalledWith('https://fcm.googleapis.com/fcm/send/abc')
  })

  it('gleicht ein vorhandenes Abonnement still ab und fragt nie nach einer Erlaubnis', async () => {
    installBrowser({ permission: 'default', subscription: fakeSubscription() })
    await syncPushSubscription()
    expect(mocks.subscribe).not.toHaveBeenCalled()

    removeBrowser()
    installBrowser({ permission: 'granted', subscription: fakeSubscription() })
    await syncPushSubscription()
    expect(mocks.subscribe).toHaveBeenCalledTimes(1)
    expect(Notification.requestPermission).not.toHaveBeenCalled()

    mocks.subscribe.mockRejectedValue(new Error('offline'))
    await expect(syncPushSubscription()).resolves.toBeUndefined()
  })

  it('bringt das Fenster nach einem Klick auf die Mitteilung zur Unterhaltung', () => {
    const { listeners } = installBrowser()
    const router = { push: vi.fn() }

    listenForNotificationClicks(router as never)
    listeners[0]!({ data: { type: 'open', url: '/chat/abc' } } as MessageEvent)
    listeners[0]!({ data: { type: 'open', url: 'https://evil.example.com/' } } as MessageEvent)
    listeners[0]!({ data: { type: 'anderes', url: '/chat/x' } } as MessageEvent)

    expect(router.push).toHaveBeenCalledTimes(1)
    expect(router.push).toHaveBeenCalledWith('/chat/abc')
  })
})
