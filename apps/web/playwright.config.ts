import { defineConfig, devices } from '@playwright/test'
import { findFreePort } from '../../scripts/ports.mjs'
import { generateVapidKeys } from '../../scripts/push-keys.mjs'
import { createDatabase, serverConnection } from './e2e/database'

// Jeder Lauf nutzt eine frische PostgreSQL-Datenbank, damit Tests unabhängig vom lokalen Stand sind (ADR-008). Die
// Konfiguration wird auch von den Worker-Prozessen geladen, darum legt nur der erste Aufruf an und merkt sich den Namen.
if (!process.env.E2E_DB_NAME) {
  const name = `weeoo_e2e_${Date.now()}`
  await createDatabase(name)
  process.env.E2E_DB_NAME = name
}
const vapid = generateVapidKeys()
const connection = `${serverConnection().replace(/;\s*$/, '')};Database=${process.env.E2E_DB_NAME}`

// Freie Ports statt fester: Läuft schon ein Dev-Server oder eine andere API, weicht der Test auf den nächsten Port aus.
// Die Werte landen in process.env, damit die Worker-Prozesse (sie laden diese Datei ebenfalls) dieselben Ports nutzen
// und die Hilfsfunktionen in e2e/helpers.ts sie lesen können. E2E_WEB_PORT und E2E_API_PORT erzwingen feste Ports.
process.env.E2E_API_PORT ??= String(await findFreePort(5272))
process.env.E2E_WEB_PORT ??= String(await findFreePort(5173, [Number(process.env.E2E_API_PORT)]))
const apiPort = process.env.E2E_API_PORT
const webPort = process.env.E2E_WEB_PORT
const webUrl = `http://localhost:${webPort}`

export default defineConfig({
  testDir: './e2e',
  globalTeardown: './e2e/global-teardown.ts',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  // Zusätzlich zur Liste im Terminal ein HTML-Bericht mit Bildern und Dauer: npx playwright show-report
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: webUrl,
    trace: 'retain-on-failure',
    // Nach jedem Test ein Bild des Endzustands (apps/web/test-results). Bei Bedarf auf 'only-on-failure' stellen.
    screenshot: 'on',
    locale: 'de-DE',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    {
      command: `dotnet run --no-launch-profile --project ../../backend/Messenger.Api --urls http://localhost:${apiPort}`,
      url: `http://localhost:${apiPort}/api/health`,
      timeout: 180_000,
      reuseExistingServer: false,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        ConnectionStrings__Postgres: connection,
        // Jede Anfrage soll sofort durch: Die Tests melden sich oft an.
        Database__MigrateOnStartup: 'true',
        RateLimiting__AuthPermitLimit: '1000',
        // Web Push mit frisch erzeugten Schlüsseln, damit die Einstellungsseite den Schalter zeigt. Verschickt wird nichts.
        Push__PublicKey: vapid.publicKey,
        Push__PrivateKey: vapid.privateKey,
        // Die Suche braucht lange Verläufe: Der Test legt sie über die API an, ohne auf das Nachrichten-Limit zu stoßen.
        RateLimiting__MessagePermitLimit: '1000',
        // Ohne Testkonten, damit der Matching-Pool nur die Nutzer der Tests enthält. Kurzes Job-Intervall, damit die Tests nicht minutenlang warten.
        Seed__Enabled: 'false',
        // Konten brauchen eine bestätigte Adresse. Die Mails liegen im lokalen Postfach, es gibt keinen Mailserver (ADR-010).
        Account__RequireEmailConfirmation: 'true',
        Account__LocalMailboxEnabled: 'true',
        Account__PublicUrl: webUrl,
        // Wer sich mit dieser Adresse anmeldet, gehört zum Moderationsteam der App (Test der App-Moderation).
        Account__AppModeratorEmails__0: 'app-team@example.test',
        Matching__RunIntervalSeconds: '2',
      },
    },
    {
      command: `npm run dev -- --port ${webPort}`,
      url: webUrl,
      env: { VITE_STATUS_POLL_MS: '2000', VITE_API_PROXY_TARGET: `http://localhost:${apiPort}` },
      timeout: 60_000,
      reuseExistingServer: false,
    },
  ],
})
