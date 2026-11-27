import { api } from '@/services/api'

/**
 * Geschützte Dateien lassen sich nicht einfach in `<img src>` einbinden, denn der Browser sendet dabei keinen
 * Anmelde-Header. Darum lädt die App sie mit Anmeldung und zeigt sie über eine temporäre Adresse im Speicher. Das hält
 * den Zugriff immer an die Anmeldung gebunden: Es gibt keinen Link, den man weitergeben könnte.
 *
 * Geladene Dateien bleiben in einem kleinen Zwischenspeicher (neueste zuerst), damit ein Bild beim Scrollen nicht
 * jedes Mal neu geladen wird. Zu alte Einträge werden freigegeben.
 */
const MAX_ENTRIES = 60
const cache = new Map<string, Promise<string>>()

const keyOf = (conversationId: string, seq: number, thumbnail: boolean) =>
  `${conversationId}:${seq}:${thumbnail ? 'thumb' : 'full'}`

function release(promise: Promise<string>) {
  void promise.then((url) => URL.revokeObjectURL(url)).catch(() => undefined)
}

/** Gibt eine Adresse zurück, unter der sich die Datei anzeigen lässt. Fehler gehen an den Aufrufer, nichts bleibt im Speicher hängen. */
export function loadAttachmentUrl(
  conversationId: string,
  seq: number,
  thumbnail: boolean,
): Promise<string> {
  const key = keyOf(conversationId, seq, thumbnail)
  const hit = cache.get(key)
  if (hit) {
    // Neu einsortieren: Zuletzt benutzt bleibt am längsten.
    cache.delete(key)
    cache.set(key, hit)
    return hit
  }

  const pending = api.chat
    .attachment(conversationId, seq, thumbnail)
    .then((blob) => URL.createObjectURL(blob))
    .catch((e) => {
      cache.delete(key)
      throw e
    })
  cache.set(key, pending)
  while (cache.size > MAX_ENTRIES) {
    const oldest = cache.keys().next().value as string
    release(cache.get(oldest)!)
    cache.delete(oldest)
  }
  return pending
}

/** Vergisst eine Nachricht, etwa weil sie gelöscht wurde. Ihre Datei ist dann weg. */
export function forgetAttachment(conversationId: string, seq: number) {
  for (const thumbnail of [true, false]) {
    const key = keyOf(conversationId, seq, thumbnail)
    const entry = cache.get(key)
    if (entry) release(entry)
    cache.delete(key)
  }
}

/** Beim Abmelden: Nichts von einem Konto bleibt für das nächste im Speicher. */
export function clearMediaCache() {
  for (const entry of cache.values()) release(entry)
  cache.clear()
}

/** Lädt eine Datei und lässt den Browser sie speichern. */
export async function downloadAttachment(
  conversationId: string,
  seq: number,
  fileName: string,
): Promise<void> {
  const url = await loadAttachmentUrl(conversationId, seq, false)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  document.body.appendChild(link)
  link.click()
  link.remove()
}
