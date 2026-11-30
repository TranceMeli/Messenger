// Service Worker für Mitteilungen (Web Push, ADR-007). Er zeigt nur an, was der Server schickt: Chat oder Absender, nie den
// Nachrichtentext. Der Satz dazu steht hier, damit er nie durch einen Push-Dienst läuft.

// Der feste Satz unter dem Titel, je Sprache. Der Server nennt die Sprache aus dem Profil im Feld `lang`.
const TEXTS = {
  de: {
    message: 'Tippe, um sie zu lesen.',
    test: 'Du bekommst jetzt Mitteilungen zu neuen Nachrichten.',
  },
  en: {
    message: 'Tap to read it.',
    test: 'You will now get notifications about new messages.',
  },
}

/** Ohne Angabe gilt die Sprache des Browsers, im Zweifel Deutsch wie überall in der App. */
function languageOf(lang) {
  const wanted = String(lang || self.navigator?.language || 'de').toLowerCase()
  return wanted.startsWith('en') ? 'en' : 'de'
}

self.addEventListener('install', () => self.skipWaiting())
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()))

self.addEventListener('push', (event) => {
  event.waitUntil(
    (async () => {
      let data = {}
      try {
        data = event.data ? event.data.json() : {}
      } catch {
        // Ohne lesbaren Inhalt zeigen wir eine neutrale Mitteilung.
      }

      // Ist WeeOo offen und sichtbar, zeigt der Chat die Nachricht schon in Echtzeit. Eine Mitteilung wäre doppelt.
      if (data.kind === 'message') {
        const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true })
        if (windows.some((w) => w.visibilityState === 'visible')) return
      }

      const isTest = data.kind === 'test'
      const text = TEXTS[languageOf(data.lang)]
      await self.registration.showNotification(data.title || 'WeeOo', {
        body: isTest ? text.test : text.message,
        // Eine Mitteilung je Chat: Weitere Nachrichten ersetzen sie, statt sich zu stapeln.
        tag: data.conversationId || 'weeoo',
        renotify: true,
        icon: '/favicon.svg',
        data: { url: data.url || '/chats' },
      })
    })(),
  )
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const url = new URL(event.notification.data?.url || '/chats', self.location.origin).href
  event.waitUntil(
    (async () => {
      const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true })
      for (const w of windows) {
        if ('focus' in w) {
          await w.focus()
          // Die App wechselt selbst zur Adresse (ohne Neuladen). Siehe listenForNotificationClicks.
          w.postMessage({ type: 'open', url: new URL(url).pathname })
          return
        }
      }
      await self.clients.openWindow(url)
    })(),
  )
})
