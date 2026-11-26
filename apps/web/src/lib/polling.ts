import { onBeforeUnmount } from 'vue'

/**
 * Abstand zwischen zwei Statusabfragen. In der Entwicklung kürzer, damit eine neue Gruppe schnell sichtbar wird.
 * Per `VITE_STATUS_POLL_MS` überschreibbar (die Browser-Tests setzen 2 Sekunden).
 */
export const STATUS_POLL_MS = Number(
  import.meta.env.VITE_STATUS_POLL_MS ?? (import.meta.env.DEV ? 5000 : 15000),
)

/**
 * Ruft `task` regelmäßig auf, bis es `false` zurückgibt oder die Komponente verschwindet.
 * Es läuft immer nur ein Aufruf gleichzeitig, und Fehler beenden die Abfrage nicht (z. B. kurzer Verbindungsabbruch).
 */
export function usePolling(task: () => Promise<boolean>, intervalMs: number = STATUS_POLL_MS) {
  let timer: ReturnType<typeof setInterval> | null = null
  let running = false

  function stop() {
    if (timer) clearInterval(timer)
    timer = null
  }

  function start() {
    stop()
    timer = setInterval(async () => {
      if (running) return
      running = true
      try {
        if ((await task()) === false) stop()
      } catch {
        // Beim nächsten Intervall erneut versuchen.
      } finally {
        running = false
      }
    }, intervalMs)
  }

  onBeforeUnmount(stop)
  return { start, stop }
}
