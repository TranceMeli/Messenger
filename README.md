# WeeOo

[Deutsch](README-de.md) · **English**

[![Tests](https://github.com/TranceMeli/Messenger/actions/workflows/tests.yml/badge.svg)](https://trancemeli.github.io/Messenger/)

WeeOo is a community messenger that automatically places people in small, lasting groups based on their interests and goals. You sign up, pick interests, and a matching service puts you into a suitable group or forms a new one with others. Nobody has to search for or create groups.

**Status:** The web version is complete and accepted up to and including phase 6 ([acceptance report](docs/abnahme-phase-6.md), in German). WeeOo currently runs locally only. Running it for other people is not prepared yet. See [Limitations](#limitations) for what is missing.

| Pick interests | Matched into a group, with reasons |
|---|---|
| ![Onboarding: choosing interests](docs/screenshots/readme/onboarding.png) | ![My groups: why you are in this group](docs/screenshots/readme/groups.png) |

![Group chat with member list](docs/screenshots/readme/chat-light.png)

## Features

- **Matching:** Automatic placement into groups by interests, goals and preferences, with understandable reasons ("Why am I here?").
- **Groups:** Roles (member, moderator, admin), leaving, blocking, reporting and moderation. The server always enforces permissions. A moderation team for the whole app decides reports against group admins.
- **Accounts without a mail server:** Email confirmation, "forgot password" and password reset work through a local mailbox at `/dev/mailbox` (there is no mail server, mails are stored and shown in development only).
- **Real-time chat:** Group chats and private conversations, delivery and read status, typing indicator, edit and delete for everyone, replies with quotes, reactions, images and files, archive and pinning.
- **Search** across chats, names and file names, with a jump to the message.
- **Privacy:** Read receipts and typing indicator can be turned off. "Last online" only on opt-in and only to the day.
- **Push notifications** in the browser (Web Push), never containing the message text.
- **German and English:** Pick the language in the page header or in the settings. It applies instantly, including server error messages and notifications, and follows you to other devices. Light and dark themes, also on narrow screens.

| Search with highlighted match | Dark theme | Mobile |
|---|---|---|
| ![Search results](docs/screenshots/readme/search.png) | ![Chat in dark mode](docs/screenshots/readme/chat-dark.png) | ![Chat on a phone](docs/screenshots/readme/chat-mobile.png) |

![Settings: notifications, privacy, appearance, language](docs/screenshots/readme/settings.png)

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22 or newer (tested with 24)
- [PostgreSQL](https://www.postgresql.org/download/) (tested with 19)
- For the E2E tests, once: `npx playwright install chromium`

Developed and tested on Windows 11.

## Quick start

1. **Create the database.** On Windows `psql` is often not on the `PATH`; call it with its full path then.

   ```powershell
   psql -U postgres -c "CREATE DATABASE weeoo;"
   ```

2. **Set the connection as a user secret.** It lives outside the project and never enters Git. The password is the one of `postgres`.

   ```powershell
   dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=weeoo;Username=postgres;Password=YOUR-PASSWORD" --project backend/Messenger.Api
   ```

3. **Install dependencies and start.**

   ```powershell
   npm install
   npm run dev
   ```

4. **Open it in the browser.** `npm run dev` prints the addresses. Defaults are http://localhost:5173 (web) and http://localhost:5272 (API, docs at `/scalar`). If a port is taken, it moves to the next free one.

On first start the API creates the tables and the test accounts.

Optional, for notifications in the browser: `npm run push:keys` generates the keys and stores them as a user secret (the private key is never shown). Then restart the API.

## Mails, confirmation and the moderation team

WeeOo has no mail server. Registration needs a confirmed address, so the mail with the link lands in a **local mailbox**: after registering you land on a page that opens it, or go to http://localhost:5173/dev/mailbox. The same mailbox holds the "forgot password" links. It only exists in development (`Account:LocalMailboxEnabled`) and is a 404 everywhere else.

The moderation team of the whole app is a list of email addresses in `Account:AppModeratorEmails`. In development `moderator@weeoo.test` is in it (a test account like the others). Whoever logs in with a confirmed address from the list gets a "Moderation" page with reports against group admins.

## Try test accounts and group formation

In development the API creates test accounts. Their credentials are in the `Seed` section of `backend/Messenger.Api/appsettings.Development.json`, not in this file. They exist in no other environment.

Luca, Nora and Ben are already set up in the matching pool (drawing, music, photography, creative projects). Log in as Mia, Tom or Anna, pick three matching interests in the onboarding and finish it. After about 20 seconds a group with four members forms, and the home page switches to the group without a reload.

## Configuration

The most important settings. All others (matching, groups, media, rate limits) are in the [configuration reference](docs/documents.md#konfiguration) (German). Secrets belong in user secrets or environment variables, never in the repository.

| Setting | Effect | Default |
|---|---|---|
| `ConnectionStrings__Postgres` | PostgreSQL connection, locally a user secret | none (required) |
| `Jwt__SigningKey` | Key for access tokens, at least 32 characters | set locally only, required in production |
| `Auth__AllowedOrigins__0` | Allowed web address for CORS and CSRF checks | none |
| `Auth__CookieSecure` | Refresh cookie only over HTTPS | `true` (locally `false`) |
| `Push__PublicKey`, `Push__PrivateKey` | VAPID keys, `npm run push:keys` | none (push is off without them) |
| `TEST_POSTGRES` | Access for the tests, without a database name | none (required for tests) |

## Development

Repository layout:

```text
apps/web/              Vue 3 web app (Vite, Pinia, Vue Router, Tailwind)
packages/              Shared packages: ui, api-client, signalr-client, models, validation, i18n
backend/               ASP.NET Core (.NET 10), clean architecture:
                       Domain → Application → Infrastructure → Api, plus tests
docs/                  Documentation, decisions (ADR), architecture
docker/                Dockerfiles and nginx configuration (untested)
```

Commands, each from the repository root:

```powershell
npm test               # frontend tests (Vitest)
npm run typecheck      # TypeScript and vue-tsc
npm run lint           # ESLint
npm run format         # Prettier
npm run test:backend   # xUnit against PostgreSQL (needs TEST_POSTGRES)
npm run test:e2e       # Playwright, starts API and web itself (needs TEST_POSTGRES)
```

For the tests, create `TEST_POSTGRES` once (server, user and password, **without** a database name) and open a new terminal afterwards. The tests create their own databases there and drop them again:

```powershell
[Environment]::SetEnvironmentVariable("TEST_POSTGRES", "Host=localhost;Port=5432;Username=postgres;Password=YOUR-PASSWORD", "User")
```

A new migration:

```powershell
cd backend
dotnet tool restore
dotnet ef migrations add <Name> --project Messenger.Infrastructure --startup-project Messenger.Api --output-dir Persistence/Migrations
```

All UI texts live in `apps/web/src/i18n/messages/` in German and English side by side; see [ADR-009](docs/decisions/ADR-009-sprachumschaltung.md).

## Documentation

Most documents are written in German.

- [Full documentation](docs/documents.md): architecture, configuration, API reference, operations, troubleshooting
- [Chat and messages](docs/architecture/messaging.md), [matching engine](docs/matching/matching-engine.md), [group permissions](docs/architecture/group-permissions.md)
- [UML diagrams](docs/architecture/uml-diagramme.md)
- [Architecture decisions](docs/decisions/) (ADR-001 to ADR-010)
- [Phase 6 acceptance](docs/abnahme-phase-6.md) with images and open points
- [Live test dashboard](https://trancemeli.github.io/Messenger/): results of every run on `main` (backend, web app, packages, end to end), with all tests searchable and the Playwright report. What is tested is described in [tests.md](tests.md).

## Contributing

A change is done when tests and lint are green, the documentation is up to date, and an architecture decision is recorded as an ADR in `docs/decisions/`. The conventions are in the [full documentation](docs/documents.md#konventionen).

## Help and support

The repository has just been published; there is no fixed support channel yet. Common problems and their solutions are under [troubleshooting](docs/documents.md#fehlerbehebung). A contact address for security reports is still missing.

## License

Not decided yet. Until a `LICENSE` file is in the repository: all rights reserved.

## Limitations

- **Web only.** Desktop (Tauri), mobile (Capacitor) and syncing across devices are not built yet.
- **Not end-to-end encrypted.** The server sees messages in plain text. Encryption is a long-term goal.
- **Not production-ready.** HTTPS, backups and virus scanning for attachments are missing. Mails are only simulated; a real mail service, changing the address, deleting the account and data export are not built. The Docker files are included but have never been started.
- **Push** is meant for Chrome, Edge and Firefox. Safari is untested.
- **Languages:** German and English. Catalog names (interests, goals) and server messages exist in both. Text members write themselves and custom interest suggestions are never translated. More languages are prepared but not built.
