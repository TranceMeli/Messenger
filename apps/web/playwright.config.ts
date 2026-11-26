import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { defineConfig, devices } from '@playwright/test'

// Jeder Lauf nutzt eine frische SQLite-Datei, damit Tests unabhängig vom lokalen Stand sind.
const dbFile = join(tmpdir(), `weeoo-e2e-${Date.now()}.db`)

// Läuft schon ein Dev-Server auf 5173, kann man die Tests mit E2E_WEB_PORT=5273 daneben starten.
const webPort = process.env.E2E_WEB_PORT ?? '5173'
const webUrl = `http://localhost:${webPort}`

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  use: {
    baseURL: webUrl,
    trace: 'retain-on-failure',
    locale: 'de-DE',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    {
      command:
        'dotnet run --no-launch-profile --project ../../backend/Messenger.Api --urls http://localhost:5272',
      url: 'http://localhost:5272/api/health',
      timeout: 180_000,
      reuseExistingServer: false,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        ConnectionStrings__Default: `Data Source=${dbFile}`,
        RateLimiting__AuthPermitLimit: '1000',
        // Ohne Testkonten, damit der Matching-Pool nur die Nutzer der Tests enthält. Kurzes Job-Intervall, damit die Tests nicht minutenlang warten.
        Seed__Enabled: 'false',
        Matching__RunIntervalSeconds: '2',
      },
    },
    {
      command: `npm run dev -- --port ${webPort}`,
      url: webUrl,
      env: { VITE_STATUS_POLL_MS: '2000' },
      timeout: 60_000,
      reuseExistingServer: false,
    },
  ],
})
