# Projektdokumentation

Diese Dokumentation beschreibt **WeeOo**: Zweck, Architektur, Installation, Betrieb, Entwicklung und Fehlerbehebung.

> **Zielgruppe:** Entwickler:innen, Betreiber:innen und Contributor:innen  
> **Projektversion:** `0.1.0` (Web-Version, noch nicht veröffentlicht)  
> **Letzte Aktualisierung:** 2026-11-27  
> **Stand der Umsetzung:** Phase 1 bis 5 und der Nachtrag zu Phase 3 sind fertig. Phase 6 ist für die Webversion abgenommen (Bearbeiten und Löschen, Antworten und Reaktionen, Medien, Archiv und Anheften mit Emoji-Knopf, Suche, Einstellungen und Datenschutz, Push, dazu der Wechsel auf PostgreSQL), siehe [Abnahme Phase 6](abnahme-phase-6.md). Die Betriebsreife (Schritt 8) ist zurückgestellt, WeeOo läuft vorerst nur lokal.

## Überblick

WeeOo ist ein Community-Messenger, der Menschen anhand ihrer Interessen und Ziele automatisch in dauerhafte Gruppen zusammenführt. Wer sich anmeldet, wählt Interessen, und ein Matching-Dienst ordnet die Person einer passenden Gruppe zu oder bildet mit anderen eine neue.

- **Was es macht:** Registrierung und Anmeldung, Profil, automatische Zuordnung zu Gruppen, Gruppenverwaltung mit Rollen, Blockieren, Melden und Moderation, Chat mit Echtzeit (Gruppenchats und private Unterhaltungen), Dateien, Antworten, Reaktionen, Archiv und Anheften.
- **Für wen es gedacht ist:** Für Menschen, die Anschluss in kleinen, dauerhaften Gruppen zu gemeinsamen Interessen suchen, ohne selbst Gruppen suchen oder gründen zu müssen.
- **Welche Probleme es löst:** Es nimmt die Suche nach einer passenden Gruppe ab, schützt mit Rollen, Blockaden und Moderation vor Belästigung und hält den Chat auf allen Geräten einer Person aktuell.
- **Was es nicht leistet:**
  - Nachrichten sind **nicht Ende-zu-Ende-verschlüsselt** (Ziel für Phase 10). Der Server kann sie lesen.
  - Es gibt noch keine Desktop-App (Phase 7), keine Mobile-App (Phase 8) und keine Synchronisierung mit Offline-Betrieb (Phase 9).
  - Das Moderationsteam der App (ADR-010) ist nur eine Liste von Adressen in der Konfiguration, ohne Oberfläche zur Verwaltung. Es entscheidet Meldungen gegen Gruppen-Admins, sonst nichts.
  - Kein Virenscan für Anhänge. Dokumente werden deshalb heruntergeladen und nie im Browser ausgeführt.
  - Die Docker-Dateien sind **noch nicht getestet**.

## Dokumentationsstruktur

Die Dokumentation orientiert sich am [Diátaxis-Modell](https://diataxis.fr/). Bisher gibt es vor allem Erklärungen und Referenz. Tutorials und eigene How-to-Seiten fehlen noch. Die wichtigsten Handlungsanleitungen stehen in diesem Dokument.

| Typ | Zweck | Wo es das heute gibt |
|---|---|---|
| Tutorials | Lernen durch ein geführtes Projekt | Noch nicht vorhanden. Als Einstieg dient der [Schnellstart](#schnellstart) |
| How-to-Guides | Ein konkretes Ziel erreichen | Abschnitte [Betrieb](#betrieb), [Entwicklung](#entwicklung) und [Fehlerbehebung](#fehlerbehebung) in diesem Dokument |
| Referenz | Präzise technische Informationen nachschlagen | [Chat und Nachrichten](architecture/messaging.md), [Gruppenrechte](architecture/group-permissions.md), [Blockieren und Melden](architecture/blocking-and-reporting.md), [UML-Diagramme](architecture/uml-diagramme.md), [API-Referenz](#api-referenz) |
| Erklärungen | Zusammenhänge und Design verstehen | [Architekturentscheidungen (ADR 001 bis 010)](#architekturentscheidungen), [Matching-Engine](matching/matching-engine.md) |

Tutorials und How-to-Guides richten sich an Handlungen, Referenz und Erklärungen an Wissen. Diese Trennung verhindert, dass Lernmaterial, Aufgabenanleitungen und API-Details vermischt werden.

## Schnellstart

### Voraussetzungen

- Betriebssystem: Windows, Linux oder macOS (entwickelt und getestet unter Windows 11)
- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22 oder neuer (getestet mit 24)
- Für die E2E-Tests: einmalig `npx playwright install chromium`
- PostgreSQL (getestet mit 19), siehe [Datenbank einrichten](#datenbank-einrichten-postgresql)

### Installation

Das Repository klonen, in den Ordner wechseln und die Abhängigkeiten installieren:

```powershell
cd <Ordner des Repositorys>
npm install
```

### Erste Ausführung

```powershell
npm run dev
```

`npm run dev` startet API und Web-App zusammen. Es nimmt die Ports 5272 (API) und 5173 (Web), weicht aber auf den nächsten freien Port aus, wenn einer belegt ist.

### Erwartetes Ergebnis

```text
API: http://localhost:5272
Web: http://localhost:5173   <- im Browser öffnen
```

Öffne die Web-Adresse im Browser. Beim ersten Start wendet die API die Migrationen auf die Datenbank `weeoo` an. In der Umgebung `Development` entstehen außerdem Testkonten (siehe [Testkonten](#testkonten-nur-entwicklung)).

### Testkonten (nur Entwicklung)

E-Mail und Passwort der Testkonten stehen im Abschnitt `Seed` der Datei `backend/Messenger.Api/appsettings.Development.json`. Sie werden nur in der Umgebung `Development` angelegt und nur, wenn `Seed:Enabled` auf `true` steht. Diese Zugangsdaten gehören nicht in Dokumentation, Tickets oder Chats.

**Gruppenbildung ausprobieren:** Luca, Nora und Ben warten fertig eingerichtet im Matching-Pool (Interessen Zeichnen, Musik, Fotografie, Kreative Projekte). Melde dich mit Mia, Tom oder Anna an, wähle im Onboarding drei dazu passende Interessen und schließe es ab. Nach etwa 20 Sekunden entsteht eine Gruppe mit vier Mitgliedern, und die Startseite wechselt ohne Neuladen von „Wird gesucht“ zur Gruppe.

## Architektur

```text
+----------------------------------------------------------+
|  Browser: Vue 3 Web-App (apps/web)                       |
|  Pinia-Stores, Vue Router, Tailwind, WeeOo-Designsystem  |
+------------+---------------------------+-----------------+
             | REST (/api)               | WebSocket (/hubs/chat)
             v                           v
+----------------------------------------------------------+
|  Vite-Proxy (Entwicklung) oder nginx (Docker)            |
+------------+---------------------------+-----------------+
             |                           |
             v                           v
+----------------------------------------------------------+
|  Messenger.Api        Controller, SignalR-Hub, Filter,   |
|                       Rate Limiting, Authentifizierung   |
+----------------------------------------------------------+
|  Messenger.Application   Schnittstellen, DTOs, Regeln    |
+----------------------------------------------------------+
|  Messenger.Infrastructure  EF Core, Dienste, Hintergrund-|
|                       jobs, Medienspeicher, SkiaSharp    |
+----------------------------------------------------------+
|  Messenger.Domain     Entitäten, Matching-Engine, Rechte |
+-----------+-----------------------------+----------------+
            |                             |
            v                             v
   PostgreSQL (weeoo)           Medienordner (Anhänge)
```

Abhängigkeiten laufen nur nach innen: `Api` → `Infrastructure` → `Application` → `Domain`. Die Domäne kennt weder Datenbank noch Web.

### Hauptkomponenten

| Komponente | Verantwortung | Wichtige Dateien |
|---|---|---|
| Web-App | Oberfläche, Zustand, Echtzeit-Anbindung | `apps/web/src/` (`views/`, `components/`, `stores/`) |
| `packages/ui` | Designsystem: Tokens und Basiskomponenten (Button, Dialog, Chip, Toast …) | `packages/ui/src/` |
| `packages/api-client` | HTTP-Client mit automatischem Token-Refresh | `packages/api-client/src/` |
| `packages/signalr-client` | Verbindung zum Chat-Hub, Wiederverbinden | `packages/signalr-client/src/` |
| `packages/models`, `packages/validation` | Gemeinsame TypeScript-Typen, Client-Validierung | `packages/models/src/`, `packages/validation/src/` |
| Authentifizierung | Registrieren, Anmelden, Refresh-Rotation, Geräte | `backend/Messenger.Infrastructure/Auth/` |
| Matching | Reine Engine und Hintergrundlauf | `backend/Messenger.Domain/Matching/`, `Messenger.Infrastructure/Matching/` |
| Gruppen und Sicherheit | Rollen, Rechtematrix, Blockieren, Melden, Moderation | `Messenger.Domain/Groups/`, `Messenger.Infrastructure/Groups/`, `…/Safety/` |
| Chat | Nachrichten, Status, Ereignisse, Anhänge | `Messenger.Infrastructure/Messaging/`, `Messenger.Api/Hubs/ChatHub.cs` |
| Medien | Typerkennung, Bildverarbeitung, Speicher | `Messenger.Infrastructure/Media/` |

### Datenfluss

Am Beispiel einer gesendeten Nachricht:

1. Die Web-App zeigt die Nachricht sofort als vorläufige an und sendet `POST /api/conversations/{id}/messages` mit einer selbst erzeugten `clientMessageId`.
2. `ConversationsController` prüft Anmeldung und Rate Limit, `SendMessageRequestValidator` die Eingabe.
3. `MessageService` verlangt über `IConversationAuthorizer` Schreibzugriff (Mitglied der Gruppe, oder beide Personen teilen eine Gruppe und keine blockiert).
4. Die Nachricht bekommt die nächste Nummer (`Seq`) der Unterhaltung und wird gespeichert. Dieselbe `clientMessageId` erzeugt nie eine zweite Nachricht.
5. Erst danach meldet `ChatEvents` das Ereignis `MessageCreated` über SignalR an alle, die die Unterhaltung gerade lesen dürfen. Die Zielgruppe wird bei jedem Ereignis neu aus der Datenbank bestimmt.
6. Die Antwort an den Absender ersetzt die vorläufige Nachricht. Empfänger laden bei Bedarf über REST nach (`afterSeq`). SignalR ist nie die Datenquelle, es meldet nur Änderungen.

Weitere Abläufe stehen in [Chat und Nachrichten](architecture/messaging.md) und in den [UML-Diagrammen](architecture/uml-diagramme.md).

### Architekturentscheidungen

| ADR | Thema |
|---|---|
| [ADR-001](decisions/ADR-001-token-speicherung.md) | Speicherung der Tokens (Access Token im Speicher, Refresh als HttpOnly-Cookie) |
| [ADR-002](decisions/ADR-002-phase-1-2-entscheidungen.md) | Grundlage, Anmeldung, Profile |
| [ADR-003](decisions/ADR-003-matching-kaltstart.md) | Matching und Kaltstart |
| [ADR-004](decisions/ADR-004-phase-4-gruppen.md) | Gruppenverwaltung, Sicherheit, Moderation |
| [ADR-005](decisions/ADR-005-phase-5-messaging.md) | Chat, Echtzeit, Status |
| [ADR-006](decisions/ADR-006-phase-3-nachtrag.md) | Matching-Seite, vorgeschlagene Interessen |
| [ADR-007](decisions/ADR-007-phase-6-chat-funktionen.md) | Phase 6: Bearbeiten, Reaktionen, Medien, Archiv, Suche, Push |
| [ADR-008](decisions/ADR-008-postgresql.md) | Wechsel der Datenbank auf PostgreSQL |
| [ADR-009](decisions/ADR-009-sprachumschaltung.md) | Sprachumschaltung Deutsch und English |
| [ADR-010](decisions/ADR-010-konten-ohne-mailserver-und-app-moderation.md) | Konten ohne Mailserver, App-Moderation |

## Konfiguration

Einstellungen stehen in `appsettings.json` und `appsettings.Development.json` oder kommen aus Umgebungsvariablen. Für verschachtelte Schlüssel gilt der doppelte Unterstrich: `Matching:MinGroupSize` wird zu `Matching__MinGroupSize`.

| Variable | Erforderlich | Standardwert | Beschreibung |
|---|:---:|---|---|
| `Jwt__SigningKey` | In Produktion ja | – | Signierschlüssel der Tokens, mindestens 32 Zeichen, nie einchecken |
| `Auth__CookieSecure` | In Produktion ja | `true` | Refresh-Cookie nur über HTTPS. Lokal über http auf `false` |
| `Auth__AllowedOrigins__0` | Ja | – | Erlaubte Web-Origin für CORS und die CSRF-Prüfung |
| `ConnectionStrings__Postgres` | Ja | – | PostgreSQL-Verbindung, zum Beispiel `Host=localhost;Database=weeoo;Username=postgres;Password=…`. Lokal als Benutzergeheimnis, im Betrieb als Umgebungsvariable |
| `Database__MigrateOnStartup` | Nein | `false` | Migrationen beim Start anwenden (Entwicklung und Docker `true`) |
| `Seed__Enabled` | Nein | `false` | Testkonten anlegen (nur in `Development`) |
| `Account__RequireEmailConfirmation` | Nein | `true` | Anmelden verlangt eine bestätigte E-Mail-Adresse (ADR-010) |
| `Account__LocalMailboxEnabled` | Nein | `false` | Lokales Postfach `/api/dev/mailbox` (es gibt keinen Mailserver). Nur Entwicklung, nie in Produktion. In `Development` an |
| `Account__PublicUrl` | Nein | `http://localhost:5173` | Adresse der Web-App, auf die die Links in den Mails zeigen |
| `Account__ConfirmationTokenHours`, `Account__ResetTokenMinutes` | Nein | `24`, `60` | Gültigkeit der Links für Bestätigung und Zurücksetzen |
| `Account__AppModeratorEmails__0` … | Nein | – | Adressen des Moderationsteams der App. Wer sich bestätigt mit einer davon anmeldet, bekommt die Rolle |
| `Matching__JobEnabled` | Nein | `true` | Matching-Hintergrundjob an oder aus |
| `Matching__RunIntervalSeconds` | Nein | `60` | Abstand zwischen zwei Matching-Läufen (Entwicklung: 15) |
| `Matching__MinGroupSize` | Nein | `4` | Ab so vielen passenden Nutzern entsteht eine neue Gruppe |
| `Matching__MinAssignmentScore` | Nein | `0,35` | Mindestpassung für eine Zuordnung |
| `Matching__MinGroupCohesion` | Nein | `0,30` | Mindestzusammenhalt für eine neue Gruppe |
| `Matching__MinActiveMembers` | Nein | `3` | Gruppen darunter gelten als „sucht Mitglieder“ und werden zuerst aufgefüllt |
| `Groups__InactiveAfterDays` | Nein | `30` | Tage ohne Aktivität, bis eine Gruppe als „ruhig“ gilt |
| `Groups__CheckIntervalSeconds` | Nein | `3600` | Abstand der Prüfung auf ruhige Gruppen |
| `Groups__JobEnabled` | Nein | `true` | Schalter für diesen Job |
| `Messaging__EditWindowMinutes` | Nein | `15` | So lange nach dem Senden lässt sich eine Nachricht bearbeiten |
| `Media__RootPath` | Nein | `media` | Ordner für Anhänge. In Docker `/data/media` im Volume |
| `Media__MaxBytes` | Nein | `10485760` | Größte erlaubte Datei (10 MB) |
| `Media__ThumbnailPixels` | Nein | `480` | Längste Seite der Bildvorschau |
| `Media__MaxPixels` | Nein | `40000000` | Größte Bildpunktzahl, Schutz vor Dekompressionsbomben |
| `RateLimiting__AuthPermitLimit`, `…WindowSeconds` | Nein | `10` pro `60` | Anmeldeversuche pro IP-Adresse |
| `RateLimiting__MessagePermitLimit`, `…WindowSeconds` | Nein | `30` pro `60` | Nachrichten, Uploads, Reaktionen und Änderungen pro Nutzer |
| `RateLimiting__ReportPermitLimit`, `…WindowSeconds` | Nein | `10` pro `3600` | Meldungen pro Nutzer |
| `RateLimiting__SuggestionPermitLimit`, `…WindowSeconds` | Nein | `10` pro `3600` | Interessen-Vorschläge pro Nutzer |
| `RateLimiting__SearchPermitLimit`, `…WindowSeconds` | Nein | `60` pro `60` | Suchanfragen pro Nutzer |
| `Push__PublicKey`, `Push__PrivateKey` | Für Push | – | VAPID-Schlüssel für Mitteilungen. Lokal: `npm run push:keys` (Benutzergeheimnis). Ohne Schlüssel ist Push aus |
| `Push__Subject` | Nein | `https://localhost` | Kontakt für die Push-Dienste, im Betrieb eine echte Adresse (`mailto:` oder https) |
| `Push__TimeToLiveSeconds` | Nein | `3600` | Wie lange ein Push-Dienst eine Mitteilung für ein ausgeschaltetes Gerät aufhebt |

### Beispiel: Umgebungsvariablen für einen lokalen Lauf ohne HTTPS

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Jwt__SigningKey = 'ein-langer-zufaelliger-schluessel-mit-mindestens-32-zeichen'
$env:Auth__CookieSecure = 'false'
$env:Auth__AllowedOrigins__0 = 'http://localhost:5173'
$env:ConnectionStrings__Postgres = 'Host=localhost;Database=weeoo;Username=postgres;Password=DEIN-PASSWORT'
$env:Database__MigrateOnStartup = 'true'
dotnet run --project backend/Messenger.Api --launch-profile http
```

Für Docker gibt es `.env.example` mit den Werten, die `docker-compose.yml` erwartet (`JWT_SIGNING_KEY`, `AUTH_COOKIE_SECURE`, `WEB_ORIGIN`).

## Betrieb

### Lokale Umgebung

```powershell
npm run dev
```

Getrennt starten geht mit `npm run dev:api` (feste Adresse `http://localhost:5272`, API-Doku unter `/scalar`) und `npm run dev:web` (`http://localhost:5173`). Die Web-App leitet `/api` und `/hubs` per Vite-Proxy an die API weiter. Dadurch ist für den Browser alles same-origin, und der HttpOnly-Refresh-Cookie funktioniert.

### Produktion (Docker)

> **Hinweis:** Die Docker-Dateien sind noch nicht getestet. Das gilt auch für SkiaSharp (Bildverarbeitung) unter Linux.

```powershell
copy .env.example .env      # danach JWT_SIGNING_KEY setzen (mindestens 32 Zeichen)
docker compose up --build
```

`docker-compose.yml` startet die API (Port 8080 im Compose-Netz, Medien im Volume `weeoo-data` unter `/data`), einen PostgreSQL-Dienst `db` (Volume `weeoo-db`, Passwort aus `POSTGRES_PASSWORD` in der `.env`) und die Web-App mit nginx (Port 8080 nach außen). nginx leitet `/api/` und `/hubs/` (WebSocket) an die API weiter und erlaubt Uploads bis 12 MB.

Vor einem echten Betrieb nötig, aber noch nicht umgesetzt: HTTPS, ein Reverse Proxy mit Zertifikat, eine Datensicherung und ein Virenscan für Anhänge.

### Gesundheitsprüfung

```powershell
curl.exe -f http://localhost:5272/api/health
curl.exe http://localhost:5272/api/version
```

`/api/health` prüft auch die Datenbank. `/api/version` nennt die Version der API.

### Logs

Die API schreibt auf die Konsole. In Docker:

```powershell
docker compose logs -f api
```

### Datensicherung und Wiederherstellung

Zum Stand einer Installation gehören **zwei** Dinge: die PostgreSQL-Datenbank (Sicherung mit `pg_dump`) und der Medienordner (`Media__RootPath`). Sichere beides zusammen, sonst zeigen wiederhergestellte Nachrichten ins Leere (Anhang in der Datenbank, Datei fehlt).

### Datenbank einrichten (PostgreSQL)

WeeOo braucht PostgreSQL (ADR-008). Entwickelt und getestet ist es mit Version 19.

1. PostgreSQL installieren (Windows: `winget install PostgreSQL.PostgreSQL` oder der Installer von postgresql.org) und das Passwort für den Benutzer `postgres` merken.
2. Die Datenbanken anlegen (Entwicklung und, falls ihr die Tests nutzt, nichts weiter, die Tests legen ihre eigenen an):

```powershell
psql -U postgres -c "CREATE DATABASE weeoo;"
```

3. Die Verbindung als **Benutzergeheimnis** setzen. Es liegt außerhalb des Projekts und kommt nie ins Git. Das Passwort steht nicht in Dateien des Repositorys:

```powershell
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=weeoo;Username=postgres;Password=DEIN-PASSWORT" --project backend/Messenger.Api
```

4. Für die Tests (Backend und E2E) eine Umgebungsvariable **ohne Datenbankname** setzen und danach ein neues Terminal öffnen. Die Tests legen darin eigene Datenbanken an und löschen sie wieder (`weeoo_t_…`, `weeoo_e2e_…`, `weeoo_test_template`):

```powershell
[Environment]::SetEnvironmentVariable("TEST_POSTGRES", "Host=localhost;Port=5432;Username=postgres;Password=DEIN-PASSWORT", "User")
```

Der Benutzer braucht das Recht, Datenbanken anzulegen (`postgres` hat es). Die Erweiterung `unaccent` legt die Migration an, sie ist ab PostgreSQL 13 ohne Superuser erlaubt.

### Datenbank-Migrationen

Migrationen liegen in `backend/Messenger.Infrastructure/Persistence/Migrations`. Eine neue anlegen:

```powershell
cd backend
dotnet tool restore
dotnet ef migrations add <Name> --project Messenger.Infrastructure --startup-project Messenger.Api --output-dir Persistence/Migrations
```

Beim Start mit `Database__MigrateOnStartup=true` werden offene Migrationen angewendet. Läuft die API noch, sperrt sie die Dateien: Beende sie vor dem Bauen (siehe [Fehlerbehebung](#fehlerbehebung)).

## API-Referenz

**Sprache:** Der Client schickt `Accept-Language: de` oder `en`. Fehlertexte (`title`, Feldmeldungen) kommen in dieser Sprache, ohne Angabe auf Deutsch.

Alle Endpunkte außer `register`, `login`, `refresh`, `health` und `version` verlangen `Authorization: Bearer <Access Token>`. Unbeteiligte bekommen für Gruppen und Unterhaltungen `404` statt `403`, damit keine Existenz verraten wird. Die ausführliche Beschreibung der Chat-Endpunkte steht in [Chat und Nachrichten](architecture/messaging.md). Eine durchsuchbare Fassung liefert die API selbst unter `/scalar` (Entwicklung).

### Übersicht

| Bereich | Endpunkt | Zweck |
|---|---|---|
| Anmeldung | `POST /api/auth/register`, `login`, `refresh`, `logout` | Konto, Sitzung, Token-Rotation (Cookie-Pfad `/api/auth`). `register` antwortet mit Bestätigungspflicht `202` ohne Sitzung |
| Konto-Mails | `POST /api/auth/confirm-email`, `resend-confirmation`, `forgot-password`, `reset-password` | Adresse bestätigen, Passwort vergessen und zurücksetzen. Antworten sind für bekannte und unbekannte Adressen gleich (ADR-010) |
| Lokales Postfach | `GET/DELETE /api/dev/mailbox` | Alle „verschickten“ Mails, nur wenn eingeschaltet, sonst 404 |
| App-Moderation | `GET /api/moderation/app-reports`, `POST …/{id}/decision` | Meldungen gegen Gruppen-Admins, nur für das Moderationsteam, sonst 404 |
| Geräte | `GET /api/devices`, `DELETE /api/devices/{id}`, `POST /api/devices/revoke-others` | Eigene Geräte ansehen und abmelden |
| Profil | `GET/PUT /api/profile/me` | Profil lesen und ändern |
| Kataloge | `GET /api/catalog/interests`, `goals` | Auswahl für das Matching |
| Interessen vorschlagen | `GET/POST /api/catalog/interests/suggestions` | Eigene Vorschläge, Freigabe ab drei Vorschlagenden |
| Matching | `GET /api/matching/me`, `GET …/status`, `PUT …/interests`, `…/goals`, `…/preferences`, `POST …/onboarding/complete` | Eigene Angaben und Status |
| Gruppen | `GET /api/groups/mine`, `GET/PUT /api/groups/{id}`, `POST …/leave`, `PUT …/mute`, `PUT …/members/{userId}/role`, `GET …/permissions` | Verwalten, Rollen vergeben, verlassen |
| Sicherheit | `GET /api/blocks`, `PUT/DELETE /api/blocks/{userId}`, `POST /api/groups/{id}/members/{userId}/report` | Blockieren und Personen melden |
| Moderation | `GET /api/groups/{id}/reports`, `POST …/reports/{reportId}/decision`, `GET /api/notices`, `POST …/{id}/acknowledge` | Meldungen entscheiden, Hinweise quittieren |
| Chat-Liste | `GET /api/conversations`, `POST /api/conversations/direct` | Liste, private Unterhaltung starten |
| Einstellungen | `GET/PUT /api/settings` | Lesebestätigungen und Tippanzeige an oder aus |
| Push | `GET /api/push/config`, `PUT /api/push/subscription`, `POST /api/push/subscription/remove`, `POST /api/push/test` | Mitteilungen auf diesem Gerät ein- und ausschalten, Testmitteilung |
| Suche | `GET /api/search?q=…&type=all\|groups\|direct&limit=` | Chats und Nachrichten durchsuchen (PostgreSQL-Volltextsuche) |
| Verlauf | `GET /api/conversations/{id}/messages?before=&afterSeq=&limit=` | Blättern und Nachladen |
| Senden | `POST /api/conversations/{id}/messages` | Text, optional als Antwort |
| Dateien | `POST /api/conversations/{id}/attachments`, `GET …/messages/{seq}/attachment[?thumbnail=true]` | Hochladen und Laden |
| Ändern | `PUT/DELETE /api/conversations/{id}/messages/{seq}` | Bearbeiten (15 Minuten), für alle löschen |
| Reaktionen | `PUT …/messages/{seq}/reaction`, `GET …/messages/{seq}/reactions` | Setzen, wer hat reagiert |
| Status | `POST …/read`, `POST …/delivered`, `GET …/messages/{seq}/receipts` | Gelesen und Zugestellt |
| Ordnen | `PUT /api/conversations/{id}/archive`, `…/pin`, `…/mute` | Archiv, Anheften (höchstens 3), Stummschalten |
| Melden | `POST /api/conversations/{id}/messages/{seq}/report` | Nachricht melden |
| System | `GET /api/health`, `GET /api/version` | Betrieb |

### Beispiel: `POST /api/conversations/{id}/messages`

**Anfrage:**

```json
{
  "clientMessageId": "6f1c2b3a-0d54-4c9e-9b0a-2a7d3f1e8c10",
  "body": "Wann treffen wir uns?",
  "replyToMessageId": null
}
```

**Antwort** (`201 Created`, bei einer Wiederholung derselben `clientMessageId` `200` mit der gespeicherten Nachricht):

```json
{
  "id": "0c8e…",
  "conversationId": "b41a…",
  "seq": 12,
  "senderId": "5d2f…",
  "senderName": "anna",
  "body": "Wann treffen wir uns?",
  "createdAt": "2026-11-27T09:22:00",
  "isMine": true,
  "senderBlockedByMe": false,
  "clientMessageId": "6f1c2b3a-0d54-4c9e-9b0a-2a7d3f1e8c10",
  "status": "Sent",
  "readCount": 0,
  "recipientCount": 3,
  "editedAt": null,
  "isDeleted": false,
  "replyTo": null,
  "reactions": [],
  "attachment": null
}
```

| Parameter | Typ | Erforderlich | Beschreibung |
|---|---|:---:|---|
| `clientMessageId` | `guid` | Ja | Vom Client vergeben. Dieselbe ID erzeugt nie eine zweite Nachricht |
| `body` | `string` | Ja | Höchstens 4000 Zeichen, nicht leer |
| `replyToMessageId` | `guid` | Nein | Original in derselben Unterhaltung, sichtbar und nicht gelöscht |

### Beispiel: Datei senden (`POST /api/conversations/{id}/attachments`)

Formular (`multipart/form-data`) mit `file`, `clientMessageId`, optional `caption` und `replyToMessageId`. Erlaubt sind JPEG, PNG, GIF, WebP, PDF, `.txt`, `.csv`, `.docx`, `.xlsx` und `.pptx` bis 10 MB. Der Typ wird aus dem Inhalt erkannt, nie aus der Endung.

### Echtzeit (SignalR, `/hubs/chat`)

Anmeldung mit dem Access Token (Query-Parameter `access_token`, nur für den Hub). Der Server entscheidet, welchen Unterhaltungen eine Verbindung beitritt. Die Ereignisse sind für alle Empfänger gleich, persönliche Angaben leitet der Client ab oder lädt sie per REST.

| Ereignis | Bedeutung |
|---|---|
| `MessageCreated` | Neue Nachricht. Trägt `replyToMessageId` und `hasAttachment`, Zitat und Datei kommen per REST |
| `MessageEdited`, `MessageDeleted` | Text geändert (mit neuem Text) beziehungsweise gelöscht (ohne Text) |
| `ReactionsChanged` | Reaktionen einer Nachricht geändert. Nennt weder Person noch Emoji |
| `StatusChanged` | Zugestellt oder gelesen, nur an die Absender der betroffenen Nachrichten |
| `Typing` | Jemand tippt (flüchtig, höchstens alle 2 Sekunden) |
| `ConversationChanged` | Liste neu laden. Gründe: `Joined`, `Revoked`, `MembersChanged`, `WritingChanged`, `ListChanged` |

### Fehlercodes

Fehler kommen als `application/problem+json` mit `title` (verständliche deutsche Meldung) und, bei Validierung, `errors` je Feld.

| Code | Bedeutung | Lösung |
|---|---|---|
| `400` | Ungültige Eingabe, nicht erlaubte oder zu große Datei, leere Nachricht | Meldung im `title` und Feld in `errors` lesen |
| `401` | Nicht angemeldet oder Token abgelaufen | Neu anmelden. Die App erneuert das Token selbst über `/api/auth/refresh` |
| `403` | Eingeloggt, aber nicht erlaubt (fehlendes Recht, fremde Nachricht, schreibgeschützte Unterhaltung) | Rolle und Rechte prüfen |
| `404` | Nicht gefunden **oder** kein Zugriff (bewusst nicht unterscheidbar) | ID prüfen, Mitgliedschaft prüfen |
| `409` | Widerspruch zum aktuellen Stand (Fenster zum Bearbeiten geschlossen, schon gemeldet, schon drei Chats angeheftet) | Meldung lesen, Stand neu laden |
| `413` | Anfrage über der Obergrenze von 11 MB | Kleinere Datei wählen |
| `423` | Konto vorübergehend gesperrt (zu viele falsche Anmeldungen) | Warten |
| `429` | Rate Limit überschritten | Kurz warten und erneut versuchen |
| `500` | Interner Fehler | Logs prüfen, Fehler melden |

## Entwicklung

### Repository klonen

```powershell
git clone <Repository-URL>
cd <Ordner des Repositorys>
```

### Abhängigkeiten installieren

```powershell
npm install
dotnet restore backend/Messenger.slnx
```

### Entwicklungsserver starten

```powershell
npm run dev
```

### Tests ausführen

```powershell
npm test               # Frontend-Unit-Tests (Vitest), aktuell 567
npm run typecheck      # TypeScript und vue-tsc
npm run lint           # ESLint
npm run test:backend   # xUnit mit Integrationstests gegen die echte API und PostgreSQL, aktuell 844
npm run test:e2e       # Playwright, startet API und Web selbst mit frischer Datenbank, aktuell 33
```

- Backend-Tests laufen gegen eine frische PostgreSQL-Datenbank je Test (Klon einer einmal migrierten Vorlage, Zugang über `TEST_POSTGRES`) und einen eigenen Medienordner. Echtzeit-Tests nutzen echte SignalR-Verbindungen (Long Polling).
- Die E2E-Tests wählen freie Ports selbst, legen eigene Konten an und räumen den Matching-Pool am Ende auf. Der Lauf erzeugt einen HTML-Bericht (`apps/web/playwright-report/`, öffnen mit `npx playwright show-report`) und ein Bild je Test (`apps/web/test-results/`).
- Das Skript `e2e/screenshots.spec.ts` läuft nur mit `SCREENSHOTS=1` und erzeugt die Bilder unter `docs/screenshots/`.

### Code-Qualität prüfen

```powershell
npm run lint
npm run typecheck
npx prettier --check apps packages
```

### Konventionen

- **Sprache:** Die Oberfläche gibt es auf Deutsch und English (ADR-009), Deutsch ist die Quellsprache. Doku und Kommentare sind deutsch, Code-Bezeichner und Testnamen englisch. Kommentare erklären das Warum, nicht das Was.
- **Texte:** Kein Text der Oberfläche steht fest in einer Vorlage oder einem Skript. Er kommt als `t('bereich.name')` aus `apps/web/src/i18n/messages/<bereich>.ts` (deutsch und englisch nebeneinander, TypeScript und ein Test prüfen, dass nichts fehlt). Servermeldungen bleiben im Quelltext deutsch und bekommen ihre englische Fassung in `ServerTexts.cs`. Ein Test liest den Quelltext und schlägt an, wenn eine Meldung fehlt. Zahlen und Daten formatierst du mit `dateFormat` und `numberFormat` aus `@weeoo/i18n`, nie mit festem `de-DE`.
- **Schichten:** Neue Regeln gehören in `Domain` oder `Application`, nie in einen Controller. Zugriffsentscheidungen laufen ausschließlich durch `IGroupAuthorizer` und `IConversationAuthorizer`. Die Oberfläche darf Knöpfe ausblenden, geprüft wird immer auf dem Server.
- **Entscheidungen:** Größere Entscheidungen kommen als ADR nach `docs/decisions/`. Jeder Schritt endet mit Tests und einer Freigabe.
- **Branches:** Bisher wird direkt auf `main` gearbeitet. Für Beiträge Dritter ist diese Konvention vorgesehen (noch nicht erzwungen):
  - `feature/<kurze-beschreibung>`: Neues Feature
  - `fix/<kurze-beschreibung>`: Fehlerbehebung
  - `docs/<kurze-beschreibung>`: Dokumentation
  - `chore/<kurze-beschreibung>`: Wartung und Tooling
- **Nicht eingecheckt:** `project/` (Mockups) und `.claude/` (lokale Werkzeugeinstellungen) bleiben unversioniert.

## Fehlerbehebung

| Problem | Mögliche Ursache | Lösung |
|---|---|---|
| `address already in use` beim Start der API | Auf Port 5272 läuft schon eine API (oft ein Überbleibsel) | `npm run dev` nimmt automatisch den nächsten freien Port. Einen Prozess auf einem Port beenden: `Get-NetTCPConnection -LocalPort 5272 -State Listen \| ForEach-Object { Stop-Process -Id $_.OwningProcess -Force }` |
| Build schlägt mit „Datei wird von Messenger.Api gesperrt“ fehl | Die laufende API hält die DLLs | `Get-Process Messenger.Api \| Stop-Process -Force`, dann neu bauen |
| `npx playwright test` meldet `EPERM … scandir 'AppData\Local\Temp\WinSAT'` | Der Befehl lief im falschen Ordner (zum Beispiel im Benutzerverzeichnis) und `npx` suchte nach einer eigenen Playwright-Version | Zuerst in `apps/web` wechseln |
| `npm run dev:api` meldet „package.json nicht gefunden“ | Nicht im Projektordner gestartet | Zuerst `cd` in den Projektordner |
| Anmeldung funktioniert lokal nicht, Cookie fehlt | `Auth__CookieSecure` steht auf `true`, die Seite läuft über http | Lokal auf `false` setzen. In Produktion nie |
| `403` bei `refresh` im Browser | Header `X-WeeOo-Csrf` fehlt oder die Origin ist nicht erlaubt | `Auth__AllowedOrigins__0` auf die Adresse der Web-App setzen |
| Testkonten fehlen | `Seed:Enabled` ist aus oder die Umgebung ist nicht `Development` | Beides prüfen, Konten stehen in `appsettings.Development.json` |
| Neue Gruppe entsteht nicht | Zu wenige passende Nutzer im Pool, oder `Matching__JobEnabled=false` | Mindestens vier passende Wartende (`Matching__MinGroupSize`), Job-Intervall beachten |
| Anhang lässt sich nicht hochladen („Dieser Dateityp ist nicht erlaubt“) | Der Server erkennt den Typ am Inhalt, nicht an der Endung | Eine echte Datei eines erlaubten Typs wählen. SVG, HTML und Skripte sind ausgeschlossen |
| Anhang zeigt „Bild konnte nicht geladen werden“ nach einer Wiederherstellung | Datenbank und Medienordner stammen aus verschiedenen Sicherungen | Beide vom selben Zeitpunkt wiederherstellen |
| Docker-Start schlägt fehl | Die Docker-Dateien sind noch nicht getestet | Fehler melden. `JWT_SIGNING_KEY` in `.env` mit mindestens 32 Zeichen setzen |
| Tests schlagen fehl, weil Ports belegt sind | Eine Dev-API läuft neben den Backend- oder E2E-Tests | Die E2E-Tests weichen aus. Bei Backend-Tests die laufende API beenden |

## Sicherheit

Melde Sicherheitslücken **nicht öffentlich über Issues**, sondern direkt bei den Projektverantwortlichen. Eine Datei `SECURITY.md` mit festem Kontakt gibt es noch nicht und sollte vor einer Veröffentlichung ergänzt werden.

Kurzfassung des Sicherheitskonzepts:

- **Tokens:** Das Access Token (JWT, 15 Minuten) liegt nur im Arbeitsspeicher der App. Das Refresh Token rotiert bei jeder Nutzung und ist im Web ein HttpOnly-Cookie (`SameSite=Strict`, Pfad `/api/auth`). Wird ein altes Token erneut verwendet, wird das Gerät widerrufen. Der Refresh-Endpunkt verlangt einen Header und prüft die Origin (CSRF). Einzelheiten: [ADR-001](decisions/ADR-001-token-speicherung.md).
- **Zugriff:** Rechte hängen an Rollen in der zentralen [Rechtematrix](architecture/group-permissions.md) und werden serverseitig geprüft. Wer eine Gruppe verlässt oder entfernt wird, verliert sofort den Zugriff auf deren Chat, auch in laufenden Verbindungen.
- **Missbrauchsschutz:** Rate Limits pro Nutzer, Blockieren, Melden mit Kopie des Textes, Moderation mit Protokoll ([Blockieren und Melden](architecture/blocking-and-reporting.md)).
- **Dateien:** Typ aus dem Inhalt, Größen- und Bildpunktgrenze, bereinigte Namen, Metadaten (Aufnahmeort) werden aus Bildern entfernt, Auslieferung mit `nosniff`, `Content-Security-Policy: sandbox` und nur mit Anmeldung.
- **Bekannte Grenzen:** Keine Ende-zu-Ende-Verschlüsselung, kein Virenscan, kein echter Mailversand (nur lokales Postfach), SignalR nur auf einer Server-Instanz.

## Weiterführende Links

- [README](../README-de.md): Kurzfassung und Befehle
- [Chat und Nachrichten](architecture/messaging.md): Nachrichten, Status, Echtzeit, Dateien, Reaktionen, Archiv
- [Gruppenrechte](architecture/group-permissions.md)
- [Blockieren und Melden](architecture/blocking-and-reporting.md)
- [UML-Diagramme](architecture/uml-diagramme.md): Datenmodell und Abläufe
- [Abnahme Phase 6](abnahme-phase-6.md): Ergebnis der Gesamtprüfung mit Bildern und offenen Punkten
- [Matching-Engine](matching/matching-engine.md)
- [Architekturentscheidungen](decisions/ADR-007-phase-6-chat-funktionen.md): ADR-001 bis ADR-010 im Ordner `docs/decisions/`
- [Screenshots](screenshots/): Seite „Matching“ in vier Varianten
