# WeeOo

**Deutsch** · [English](README.md)

[![Tests](https://github.com/TranceMeli/Messenger/actions/workflows/tests.yml/badge.svg)](https://trancemeli.github.io/Messenger/)

WeeOo ist ein Community-Messenger, der Menschen anhand ihrer Interessen und Ziele automatisch in kleine, dauerhafte Gruppen führt. Wer sich anmeldet, wählt Interessen, und ein Matching-Dienst ordnet die Person einer passenden Gruppe zu oder bildet mit anderen eine neue. Niemand muss selbst Gruppen suchen oder gründen.

**Stand:** Die Web-Version ist bis einschließlich Phase 6 fertig und abgenommen ([Abnahmebericht](docs/abnahme-phase-6.md)). WeeOo läuft vorerst nur lokal, ein Betrieb für andere ist noch nicht vorbereitet. Was fehlt, steht unter [Grenzen](#grenzen).

## Features

- **Matching:** Automatische Zuordnung zu Gruppen nach Interessen, Zielen und Vorlieben, mit nachvollziehbaren Gründen („Warum bin ich hier?“).
- **Gruppen:** Rollen (Mitglied, Moderator, Admin), Verlassen, Blockieren, Melden und Moderation. Die Rechte prüft immer der Server. Ein Moderationsteam für die ganze App entscheidet Meldungen gegen Gruppen-Admins.
- **Konten ohne Mailserver:** E-Mail-Bestätigung, „Passwort vergessen“ und Zurücksetzen laufen über ein lokales Postfach unter `/dev/mailbox` (es gibt keinen Mailserver, die Mails werden gespeichert und nur in der Entwicklung angezeigt).
- **Chat in Echtzeit:** Gruppenchats und private Unterhaltungen, Lese- und Zustellstatus, Tippanzeige, Nachrichten bearbeiten und für alle löschen, Antworten mit Zitat, Reaktionen, Bilder und Dateien, Archiv und Anheften.
- **Suche** in Chats, Namen und Dateinamen, mit Sprung zur Nachricht.
- **Datenschutz:** Lesebestätigungen und Tippanzeige abschaltbar, „Zuletzt online“ nur nach Freigabe und nur auf den Tag genau.
- **Push-Mitteilungen** im Browser (Web Push), ohne Nachrichtentext.
- **Deutsch und English:** Die Sprache wählst du im Kopf jeder Seite oder in den Einstellungen. Sie gilt sofort, auch für Fehlermeldungen vom Server und Mitteilungen, und folgt dir auf andere Geräte. Dazu Hell und Dunkel, auch in Handybreite.

## Voraussetzungen

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22 oder neuer (getestet mit 24)
- [PostgreSQL](https://www.postgresql.org/download/) (getestet mit 19)
- Für die E2E-Tests einmalig: `npx playwright install chromium`

Entwickelt und getestet unter Windows 11.

## Schnellstart

1. **Datenbank anlegen.** `psql` liegt unter Windows oft nicht im `PATH`, dann mit vollem Pfad aufrufen.

   ```powershell
   psql -U postgres -c "CREATE DATABASE weeoo;"
   ```

2. **Verbindung als Benutzergeheimnis setzen.** Es liegt außerhalb des Projekts und kommt nie ins Git. Das Passwort ist das von `postgres`.

   ```powershell
   dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=weeoo;Username=postgres;Password=DEIN-PASSWORT" --project backend/Messenger.Api
   ```

3. **Abhängigkeiten installieren und starten.**

   ```powershell
   npm install
   npm run dev
   ```

4. **Im Browser öffnen:** `npm run dev` nennt die Adressen. Standard sind http://localhost:5173 (Web) und http://localhost:5272 (API, Doku unter `/scalar`). Ist ein Port belegt, weicht es auf den nächsten freien aus.

Beim ersten Start legt die API die Tabellen an und erzeugt die Testkonten.

Optional, für Mitteilungen im Browser: `npm run push:keys` erzeugt die Schlüssel und legt sie als Benutzergeheimnis ab (der private Schlüssel wird nie angezeigt). Danach die API neu starten.

## Mails, Bestätigung und Moderationsteam

WeeOo hat keinen Mailserver. Die Registrierung verlangt eine bestätigte Adresse, deshalb landet die Mail mit dem Link in einem **lokalen Postfach**: Nach der Registrierung öffnet eine Seite es, oder du gehst auf http://localhost:5173/dev/mailbox. Im selben Postfach liegen die Links für „Passwort vergessen“. Es gibt es nur in der Entwicklung (`Account:LocalMailboxEnabled`), überall sonst ist es ein 404.

Das Moderationsteam der ganzen App ist eine Liste von Adressen in `Account:AppModeratorEmails`. In der Entwicklung steht `moderator@weeoo.test` darin (ein Testkonto wie die anderen). Wer sich mit einer bestätigten Adresse aus der Liste anmeldet, bekommt die Seite „Moderation“ mit Meldungen gegen Gruppen-Admins.

## Testkonten und Gruppenbildung ausprobieren

In der Entwicklung legt die API Testkonten an. Die Zugangsdaten stehen im Abschnitt `Seed` von `backend/Messenger.Api/appsettings.Development.json`, nicht in dieser Datei. Es gibt sie in keiner anderen Umgebung.

Luca, Nora und Ben warten fertig eingerichtet im Matching-Pool (Zeichnen, Musik, Fotografie, Kreative Projekte). Melde dich mit Mia, Tom oder Anna an, wähle im Onboarding drei dazu passende Interessen und schließe es ab. Nach etwa 20 Sekunden entsteht eine Gruppe mit vier Mitgliedern, und die Startseite wechselt ohne Neuladen zur Gruppe.

## Konfiguration

Die wichtigsten Einstellungen. Alle weiteren (Matching, Gruppen, Medien, Rate Limits) stehen in der [Konfigurationsreferenz](docs/documents.md#konfiguration). Geheimnisse gehören in Benutzergeheimnisse oder Umgebungsvariablen, nie ins Repository.

| Einstellung | Wirkung | Vorgabe |
|---|---|---|
| `ConnectionStrings__Postgres` | PostgreSQL-Verbindung, lokal als Benutzergeheimnis | – (Pflicht) |
| `Jwt__SigningKey` | Schlüssel für Zugriffstokens, mindestens 32 Zeichen | nur lokal gesetzt, in Produktion Pflicht |
| `Auth__AllowedOrigins__0` | Erlaubte Web-Adresse für CORS und CSRF-Prüfung | – |
| `Auth__CookieSecure` | Refresh-Cookie nur über HTTPS | `true` (lokal `false`) |
| `Push__PublicKey`, `Push__PrivateKey` | VAPID-Schlüssel, `npm run push:keys` | – (ohne sie ist Push aus) |
| `TEST_POSTGRES` | Zugang für die Tests, ohne Datenbankname | – (für Tests Pflicht) |

## Entwicklung

Aufbau des Repositories:

```text
apps/web/              Vue-3-Web-App (Vite, Pinia, Vue Router, Tailwind)
packages/              Gemeinsame Pakete: ui, api-client, signalr-client, models, validation
backend/               ASP.NET Core (.NET 10), Clean Architecture:
                       Domain → Application → Infrastructure → Api, dazu Tests
docs/                  Dokumentation, Entscheidungen (ADR), Architektur
docker/                Dockerfiles und nginx-Konfiguration (ungetestet)
```

Befehle, jeweils im Repository-Stamm:

```powershell
npm test               # Frontend-Tests (Vitest)
npm run typecheck      # TypeScript und vue-tsc
npm run lint           # ESLint
npm run format         # Prettier
npm run test:backend   # xUnit gegen PostgreSQL (braucht TEST_POSTGRES)
npm run test:e2e       # Playwright, startet API und Web selbst (braucht TEST_POSTGRES)
```

Für die Tests legst du `TEST_POSTGRES` einmalig an (Server, Benutzer und Passwort, **ohne** Datenbankname) und öffnest danach ein neues Terminal. Die Tests legen darin eigene Datenbanken an und löschen sie wieder:

```powershell
[Environment]::SetEnvironmentVariable("TEST_POSTGRES", "Host=localhost;Port=5432;Username=postgres;Password=DEIN-PASSWORT", "User")
```

Eine neue Migration:

```powershell
cd backend
dotnet tool restore
dotnet ef migrations add <Name> --project Messenger.Infrastructure --startup-project Messenger.Api --output-dir Persistence/Migrations
```

## Dokumentation

- [Gesamtdokumentation](docs/documents.md): Architektur, Konfiguration, API-Referenz, Betrieb, Fehlerbehebung
- [Chat und Nachrichten](docs/architecture/messaging.md), [Matching-Engine](docs/matching/matching-engine.md), [Gruppenrechte](docs/architecture/group-permissions.md)
- [UML-Diagramme](docs/architecture/uml-diagramme.md)
- [Architekturentscheidungen](docs/decisions/) (ADR-001 bis ADR-010)
- [Abnahme Phase 6](docs/abnahme-phase-6.md) mit Bildern und offenen Punkten
- [Live-Test-Dashboard](https://trancemeli.github.io/Messenger/): Ergebnisse jedes Laufs auf `main` (Backend, Web-App, Pakete, Ende zu Ende), alle Tests durchsuchbar, dazu der Playwright-Bericht. Was getestet wird, steht in [tests.md](tests.md) (Englisch).

## Beitrag leisten

Eine Änderung ist fertig, wenn Tests und Lint grün sind, die Doku nachgeführt ist und eine Architekturentscheidung als ADR in `docs/decisions/` steht. Die Konventionen stehen in der [Gesamtdokumentation](docs/documents.md#konventionen).

## Hilfe und Support

Das Repository ist noch nicht veröffentlicht, es gibt deshalb keinen Issue Tracker und keinen festen Support-Weg. Häufige Probleme und ihre Lösungen stehen unter [Fehlerbehebung](docs/documents.md#fehlerbehebung). Eine Kontaktadresse für Sicherheitsmeldungen fehlt noch.

## Lizenz

Noch nicht festgelegt. Bis eine `LICENSE`-Datei im Repository liegt, gilt: alle Rechte vorbehalten.

## Grenzen

- **Nur Web.** Desktop (Tauri), Mobile (Capacitor) und die Synchronisierung über mehrere Geräte sind noch nicht gebaut.
- **Nicht Ende-zu-Ende-verschlüsselt.** Der Server sieht Nachrichten im Klartext. Verschlüsselung ist ein langfristiges Ziel.
- **Nicht betriebsbereit.** Es fehlen HTTPS, Datensicherung und Virenscan für Anhänge. Mails werden nur simuliert, ein echter Maildienst, Adresse ändern, Konto löschen und Datenexport sind nicht gebaut. Die Docker-Dateien liegen bei, sind aber nie gestartet worden.
- **Push** ist nur mit Chrome, Edge und Firefox gedacht. Safari ist ungeprüft.
- **Sprachen:** Deutsch und English. Namen aus dem Katalog (Interessen, Ziele) und die Meldungen des Servers sind in beiden Sprachen vorhanden. Texte, die Mitglieder selbst schreiben, und eigene Interessen-Vorschläge werden nie übersetzt. Weitere Sprachen sind vorbereitet, aber nicht gebaut.
