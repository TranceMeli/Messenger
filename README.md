# WeeOo

Community-Messenger, der Menschen anhand ihrer Interessen und Ziele automatisch in dauerhafte Gruppen zusammenführt.
Dieses Repository ist ein Monorepo. Aktueller Stand: **Phase 1 (Projektgrundlage) und Phase 2 (Authentifizierung und Profile)** für die Web-Version.

## Struktur

```text
apps/web/            Vue 3 Web-App (Vite, Pinia, Vue Router, Tailwind)
packages/ui/         Design-Tokens und Basiskomponenten
packages/api-client/ HTTP-Client mit automatischem Token-Refresh
packages/models/     Gemeinsame TypeScript-Typen
packages/validation/ Client-seitige Validierung
backend/             ASP.NET Core (.NET 10), Clean Architecture
docs/decisions/      Architekturentscheidungen (ADR)
docker/              Dockerfiles und nginx-Konfiguration
```

Backend-Projekte: `Messenger.Domain` → `Messenger.Application` → `Messenger.Infrastructure` → `Messenger.Api`, dazu `Messenger.Tests`.

## Voraussetzungen

- .NET SDK 10
- Node.js 22 oder neuer (getestet mit 24)
- Für E2E-Tests: `npx playwright install chromium`

## Lokal starten

```powershell
npm install
npm run dev:api     # API auf http://localhost:5272 (Scalar-Doku unter /scalar)
npm run dev:web     # Web-App auf http://localhost:5173
```

Die Web-App leitet `/api` per Vite-Proxy an die API weiter. Für den Browser ist alles same-origin,
dadurch funktioniert der HttpOnly-Refresh-Cookie. In der Entwicklung legt die API die SQLite-Datei `weeoo.db` selbst an und wendet die Migrationen an.

## Testkonten (nur Entwicklung)

Beim Start der API in der Umgebung `Development` werden Testkonten angelegt, falls sie noch nicht existieren.
E-Mail und Passwort stehen im Abschnitt `Seed` in `backend/Messenger.Api/appsettings.Development.json`.
Die Konten gibt es in keiner anderen Umgebung. Wer eigene Konten braucht, ergänzt dort einen Eintrag.

**Gruppenbildung ausprobieren:** Luca, Nora und Ben sind fertig eingerichtet und warten im Matching-Pool (Interessen Zeichnen, Musik, Fotografie, Kreative Projekte). Melde dich mit Mia, Tom oder Anna an, wähle im Onboarding z. B. Zeichnen, Musik und Fotografie, und schließe es ab. Innerhalb von etwa 20 Sekunden (Job-Intervall 15 Sekunden plus Abfrage der Oberfläche alle 5 Sekunden) entsteht eine Gruppe mit vier Mitgliedern. Die Startseite wechselt ohne Neuladen von „Wird gesucht“ zur Gruppe, unter „Gruppen“ steht, warum du dort gelandet bist.

## Tests

```powershell
npm test               # Frontend-Unit-Tests (Vitest)
npm run typecheck      # TypeScript / vue-tsc
npm run lint           # ESLint
npm run test:backend   # xUnit, inklusive Integrationstests gegen die echte API
npm run test:e2e       # Playwright (startet API und Web selbst, frische Datenbank)
```

## Authentifizierung (Kurzfassung, Details in `docs/decisions/ADR-001-token-speicherung.md`)

- Access Token (JWT, 15 Minuten) liegt nur im Arbeitsspeicher der App.
- Refresh Token rotiert bei jeder Nutzung und ist im Web ein HttpOnly-Cookie (`SameSite=Strict`, Pfad `/api/auth`).
- Wird ein alter Refresh Token erneut verwendet, wird das Gerät widerrufen.
- Der Refresh-Endpunkt verlangt den Header `X-WeeOo-Csrf` und prüft die Origin.
- Native Apps (später) übertragen den Refresh Token im Request-Body und speichern ihn in Keychain/Keystore.

## Konfiguration

| Einstellung | Bedeutung |
|---|---|
| `Jwt__SigningKey` | Pflicht in Produktion, mindestens 32 Zeichen, nie einchecken |
| `Auth__CookieSecure` | In Produktion `true` (nur HTTPS) |
| `Auth__AllowedOrigins__0` | Erlaubte Web-Origin für CORS und CSRF-Prüfung |
| `ConnectionStrings__Default` | SQLite-Datei, z. B. `Data Source=weeoo.db` |
| `Database__MigrateOnStartup` | Migrationen beim Start anwenden |
| `Matching__JobEnabled` | Matching-Hintergrundjob an oder aus (Vorgabe: an) |
| `Matching__RunIntervalSeconds` | Abstand zwischen zwei Matching-Läufen (Vorgabe: 60, Entwicklung: 15) |
| `Matching__MinGroupSize` | Ab wie vielen passenden Nutzern eine neue Gruppe entsteht (Vorgabe: 4) |
| `Matching__MinAssignmentScore`, `Matching__MinGroupCohesion` | Mindestpassung für eine Zuordnung bzw. für eine neue Gruppe (0,35 bzw. 0,30) |

## Datenbank-Migrationen

```powershell
cd backend
dotnet tool restore
dotnet ef migrations add <Name> --project Messenger.Infrastructure --startup-project Messenger.Api --output-dir Persistence/Migrations
```

## Docker

`docker-compose.yml` startet API und Web (nginx). Vorher `.env` aus `.env.example` erstellen. **Hinweis:** Die Docker-Dateien sind noch nicht getestet.

## Matching (Kurzfassung, Details in `docs/matching/matching-engine.md`)

Nach dem Onboarding wartet ein Nutzer im Pool. Ein Hintergrundjob (`MatchingBackgroundService`) ordnet Wartende bestehenden Gruppen zu und bildet aus dem Rest neue Gruppen, sobald genug passende Menschen da sind. Die Entscheidungen trifft die reine Matching-Engine, der Lauf speichert sie samt Gründen. Wer eine Gruppe verlassen hat, bekommt sie nie wieder zugeordnet.

## Nicht Teil dieses Stands

Gruppe verlassen, stummschalten und Moderation (Rollen sind angelegt, Berechtigungen folgen), Chat (SignalR), Tauri-Desktop, Capacitor-Mobile, Multi-Device-Sync und Ende-zu-Ende-Verschlüsselung.
Nachrichten sind **nicht** Ende-zu-Ende-verschlüsselt. E2E ist ein langfristiges Ziel (Phase 10).
