# WeeOo

Community-Messenger, der Menschen anhand ihrer Interessen und Ziele automatisch in dauerhafte Gruppen zusammenführt.
Dieses Repository ist ein Monorepo. Aktueller Stand: **Phase 1 bis 5** für die Web-Version (Projektgrundlage, Authentifizierung und Profile, automatisches Matching mit Gruppenbildung, Gruppenverwaltung mit Moderation, Chat in Echtzeit) und **Phase 6, Schritt 1 bis 4**: Bearbeiten und Löschen, Antworten und Reaktionen, Dateien und Bilder, Archiv, Anheften und Emoji-Knopf.

Eine ausführliche Dokumentation mit Architektur, Betrieb, API-Referenz und Fehlerbehebung steht in [docs/documents.md](docs/documents.md).

## Struktur

```text
apps/web/            Vue 3 Web-App (Vite, Pinia, Vue Router, Tailwind)
packages/ui/         Design-Tokens und Basiskomponenten
packages/api-client/ HTTP-Client mit automatischem Token-Refresh
packages/signalr-client/ Verbindung zum Chat-Hub (Echtzeit)
packages/models/     Gemeinsame TypeScript-Typen
packages/validation/ Client-seitige Validierung
backend/             ASP.NET Core (.NET 10), Clean Architecture
docs/decisions/      Architekturentscheidungen (ADR)
docs/architecture/   Rechte, Sicherheit, UML-Diagramme
docs/matching/       Funktionsweise der Matching-Engine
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
npm run dev         # API und Web-App zusammen, mit automatisch freien Ports
```

`npm run dev` nimmt 5272 (API) und 5173 (Web), weicht aber auf den nächsten freien Port aus, wenn einer belegt ist, und
nennt beim Start die Adressen. Die Web-App bekommt die API-Adresse automatisch mit. Die E2E-Tests (`npm run test:e2e`)
suchen sich ihre Ports ebenfalls selbst. Zum getrennten Starten gibt es weiter `npm run dev:api` (feste Adresse
http://localhost:5272, Scalar-Doku unter `/scalar`) und `npm run dev:web` (http://localhost:5173).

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
| `Matching__MinActiveMembers` | Gruppen darunter gelten als „sucht Mitglieder“ und werden zuerst aufgefüllt (Vorgabe: 3) |
| `Groups__InactiveAfterDays` | Nach so vielen Tagen ohne Aktivität gilt eine Gruppe als „ruhig“ (Vorgabe: 30) |
| `Groups__CheckIntervalSeconds`, `Groups__JobEnabled` | Abstand der Prüfung auf ruhige Gruppen (Vorgabe: 3600) und Schalter für den Job |
| `Media__RootPath` | Ordner für Anhänge (Vorgabe: `media` im API-Ordner, in Docker `/data/media` im Volume) |
| `Media__MaxBytes`, `Media__ThumbnailPixels`, `Media__MaxPixels` | Größte Datei (Vorgabe 10 MB), Seitenlänge der Vorschau (480) und größte Bildpunktzahl (40 Mio.) |
| `Messaging__EditWindowMinutes` | So lange nach dem Senden lässt sich eine Nachricht bearbeiten (Vorgabe: 15) |
| `RateLimiting__MessagePermitLimit`, `RateLimiting__MessageWindowSeconds` | Nachrichten pro Nutzer und Zeitfenster (Vorgabe: 30 pro 60 Sekunden) |
| `RateLimiting__ReportPermitLimit`, `RateLimiting__ReportWindowSeconds` | Meldungen pro Nutzer und Zeitfenster (Vorgabe: 10 pro 3600 Sekunden) |
| `RateLimiting__SuggestionPermitLimit`, `RateLimiting__SuggestionWindowSeconds` | Interessen-Vorschläge pro Nutzer und Zeitfenster (Vorgabe: 10 pro 3600 Sekunden) |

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

## Chat (Kurzfassung, Details in `docs/architecture/messaging.md`)

Jede Gruppe hat einen Gruppenchat. Private Unterhaltungen starten aus der Mitgliederliste einer gemeinsamen Gruppe. Nachrichten werden zuerst gespeichert und sind per REST abrufbar, SignalR (`/hubs/chat`) meldet nur Änderungen in Echtzeit. Jede Nachricht hat eine fortlaufende Nummer, über die ein Client nach einer Verbindungspause nachlädt. Wer eine Gruppe verlässt oder entfernt wird, verliert sofort den Zugriff auf deren Chat. In der Entwicklung leitet der Vite-Proxy `/hubs` per WebSocket an die API weiter.

## Nicht Teil dieses Stands

Suche, Push-Benachrichtigungen, Online-Status und Datenschutz-Einstellungen (Phase 6, Schritt 5 bis 7), Tauri-Desktop, Capacitor-Mobile, Multi-Device-Sync und Ende-zu-Ende-Verschlüsselung.
Nachrichten sind **nicht** Ende-zu-Ende-verschlüsselt. E2E ist ein langfristiges Ziel (Phase 10).
