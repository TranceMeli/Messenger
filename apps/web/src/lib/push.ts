import type { Router } from 'vue-router'
import { api } from '@/services/api'

/**
 * Mitteilungen auf diesem Gerät (Web Push). Die Zustände entsprechen dem Mockup „Einstellungen“:
 * - `on`: eingeschaltet, `off`: ausgeschaltet,
 * - `blocked`: der Browser erlaubt keine Mitteilungen (nur der Nutzer kann das in den Website-Einstellungen ändern),
 * - `unavailable`: hier nicht möglich, entweder unterstützt der Browser es nicht oder der Server ist nicht eingerichtet.
 */
export type PushState = 'on' | 'off' | 'blocked' | 'unavailable'
export type UnavailableReason = 'browser' | 'server'

export interface PushStatus {
  state: PushState
  reason?: UnavailableReason
}

export function browserSupportsPush(): boolean {
  return (
    typeof navigator !== 'undefined' &&
    'serviceWorker' in navigator &&
    typeof window !== 'undefined' &&
    'PushManager' in window &&
    'Notification' in window
  )
}

/** Der Schlüssel des Servers kommt als base64url, der Browser verlangt Bytes. */
export function urlBase64ToBytes(value: string): Uint8Array<ArrayBuffer> {
  const padded = value
    .replace(/-/g, '+')
    .replace(/_/g, '/')
    .padEnd(Math.ceil(value.length / 4) * 4, '=')
  const raw = atob(padded)
  const bytes = new Uint8Array(new ArrayBuffer(raw.length))
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i)
  return bytes
}

async function registration(): Promise<ServiceWorkerRegistration> {
  const existing = await navigator.serviceWorker.getRegistration('/')
  return existing ?? navigator.serviceWorker.register('/sw.js')
}

function toBody(sub: PushSubscription) {
  const json = sub.toJSON()
  return {
    endpoint: sub.endpoint,
    keys: { p256dh: json.keys?.p256dh ?? '', auth: json.keys?.auth ?? '' },
  }
}

/** Wie es um Mitteilungen auf diesem Gerät steht. Fragt den Server, ob er Mitteilungen kann. */
export async function pushStatus(): Promise<PushStatus> {
  if (!browserSupportsPush()) return { state: 'unavailable', reason: 'browser' }
  const config = await api.push.config()
  if (!config.enabled) return { state: 'unavailable', reason: 'server' }
  if (Notification.permission === 'denied') return { state: 'blocked' }
  const sub = await (
    await navigator.serviceWorker.getRegistration('/')
  )?.pushManager.getSubscription()
  return { state: Notification.permission === 'granted' && sub ? 'on' : 'off' }
}

/**
 * Schaltet Mitteilungen ein. Muss aus einem Klick kommen, denn nur dann darf der Browser fragen. Gibt den neuen Zustand
 * zurück: `blocked`, wenn der Nutzer ablehnt. Scheitert die Anmeldung beim Server, wird das Abonnement im Browser wieder
 * entfernt, damit nicht die eine Seite „an“ und die andere „aus“ sagt.
 */
export async function enablePush(): Promise<PushState> {
  if (!browserSupportsPush()) return 'unavailable'
  const config = await api.push.config()
  if (!config.enabled || !config.publicKey) return 'unavailable'

  const permission = await Notification.requestPermission()
  if (permission === 'denied') return 'blocked'
  if (permission !== 'granted') return 'off'

  const reg = await registration()
  await navigator.serviceWorker.ready
  const sub =
    (await reg.pushManager.getSubscription()) ??
    (await reg.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: urlBase64ToBytes(config.publicKey),
    }))
  try {
    await api.push.subscribe(toBody(sub))
  } catch (e) {
    await sub.unsubscribe()
    throw e
  }

  return 'on'
}

export async function disablePush(): Promise<void> {
  const sub = await (
    await navigator.serviceWorker.getRegistration('/')
  )?.pushManager.getSubscription()
  if (!sub) return
  const endpoint = sub.endpoint
  await sub.unsubscribe()
  await api.push.unsubscribe(endpoint)
}

/**
 * Meldet ein vorhandenes Abonnement dieses Browsers beim Server für den angemeldeten Nutzer an. Nötig nach einer neuen
 * Anmeldung (neues Gerät) oder wenn der Server es vergessen hat. Fragt nie nach einer Erlaubnis und tut nichts, wenn
 * Mitteilungen aus sind. Fehler bleiben still, es ist ein Abgleich im Hintergrund.
 */
export async function syncPushSubscription(): Promise<void> {
  try {
    if (!browserSupportsPush() || Notification.permission !== 'granted') return
    const sub = await (
      await navigator.serviceWorker.getRegistration('/')
    )?.pushManager.getSubscription()
    if (sub) await api.push.subscribe(toBody(sub))
  } catch {
    // Der nächste Start gleicht erneut ab.
  }
}

/** Ein Klick auf eine Mitteilung bringt das offene Fenster zur Unterhaltung, ohne die Seite neu zu laden. */
export function listenForNotificationClicks(router: Router) {
  if (typeof navigator === 'undefined' || !('serviceWorker' in navigator)) return
  navigator.serviceWorker.addEventListener('message', (event: MessageEvent) => {
    const data = event.data as { type?: string; url?: string } | undefined
    if (data?.type === 'open' && typeof data.url === 'string' && data.url.startsWith('/'))
      void router.push(data.url)
  })
}
