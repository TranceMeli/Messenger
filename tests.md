# Tests

Status: 2026-12-14, after accounts without a mail server and the app moderation team (ADR-010). This document describes what is tested in WeeOo and how to run it. The detailed phase 6 acceptance is in the [acceptance report](docs/abnahme-phase-6.md) (German).

The latest results of every run on `main` are in the [live test dashboard](https://trancemeli.github.io/Messenger/), with all tests searchable and the Playwright report.

## Summary

| Layer | Tool | Count | Result |
|---|---|---|---|
| Backend (domain, services, API, real time) | xUnit against real PostgreSQL | 906 | all passed |
| Web app (components, stores, helpers) | Vitest, jsdom | 1240 | all passed |
| Shared packages (`ui`, `validation`, `api-client`, `signalr-client`, `i18n`) | Vitest | 70 | all passed |
| End to end (browser, multiple sessions, real time) | Playwright, Chromium | 48 | 46 passed, 2 skipped |
| Accessibility | axe (WCAG 2.1 A and AA) | 13 views in light, dark and phone width, plus the English login and registration and the new account pages in German and English | 0 violations |
| Types and style | `vue-tsc`, `tsc`, ESLint, Prettier | all workspaces | no errors |

The two skipped E2E tests only run on request because they write files (screenshots and the acceptance run, see [Running](#running)).

## Approach

- **Real database, not an approximation.** Backend tests run against PostgreSQL (ADR-008). A template database is migrated once per run, every test clones it and drops the clone afterwards. This catches errors that only appear with PostgreSQL (triggers, full-text search, timestamp precision).
- **The whole API, not just services.** Most backend tests go through HTTP against the real host (`ApiFactory`), including authentication, filters, rate limiting and error mapping.
- **Several people at once.** The E2E tests open multiple browser sessions with their own accounts and check that changes arrive live for the others.
- **Every bug gets a test.** Each defect found during acceptance received a test that prevents it from coming back.
- **The server enforces permissions.** Tests check access through the API as well as the UI: a hidden button does not count as protection.

## Backend (906 tests)

The table counts test methods. Theories with several inputs run as individual cases, so the sum is lower than 906.

| Area | Test methods | What is checked |
|---|---|---|
| Matching | 174 | Scoring (interests, goals, times, size, openness), group proposals, naming, background service runs, persistence, blocked people are never placed together, cold start |
| Authentication and profile | 33 | Registration, login, token rotation, HttpOnly cookie, lockout after failed attempts, devices, validation, profile and visibility |
| Groups and safety | 130 | Roles and permissions, leaving, role handover, refilling, blocking, reporting, moderation (warn, remove, dismiss), outsiders get 404 |
| Chat and messages | 203 | Sending and idempotency, ordering, delivery and read status, typing, unread counts, edit (time window) and delete, replies, reactions, archive and pinning, history from the join date |
| Media | 54 | Type check on content, size and pixel limits, thumbnails, access for members only, image quotes |
| Real time (SignalR) | 39 | Events reach the right recipients, never blockers or people who left, reconnecting |
| Search | 17 | Highlighted hits, accents and case, permissions (own chats only, nothing before the join date, nothing deleted, no blocked people) |
| Privacy settings | 10 | Read receipts and typing indicator work in both directions, enforced on the server |
| Push notifications | 22 | Subscription validation, known push services only, recipients (not the sender, muted users or blockers), never the message text, language per profile, delivery against a local push service (VAPID, encryption) |
| Accounts without a mail server | 23 | Registration without a session, confirmation links (single use, wrong user, broken token), login before confirmation, resend, forgot password gives the same answer for known and unknown addresses, reset ends all sessions and lifts a lockout, weak passwords keep the link usable, link lifetimes, mails in the request language, local mailbox switched off |
| App moderation team | 14 | Only configured addresses join (case-insensitive, nobody can grant it to themselves), queue holds reports against group admins only, everyone else gets 404, warn, dismiss and remove with notices, the group never ends up without an admin, parties do not decide their own report |
| Language switch | 10 | `Accept-Language`, English error texts, numbers inside texts, **every message in the source code has an English version** |
| Other | 11 | Catalog, test accounts, timestamp precision (microseconds) |

## Web app (1240 tests)

Components, stores and helpers, each with a mocked API. Focus areas:

- **Chat:** message list, bubbles, status, menus, replies, reactions, attachments and upload errors, image viewer, emoji picker, search, archive and pinning. Plus the race conditions that occur in practice: older responses never overwrite newer ones, catching up after a connection loss, the "New messages" divider.
- **Pages:** login, registration, onboarding, matching settings, groups, group detail, moderation, profile, settings, devices, push states (on, off, blocked, unavailable).
- **Language:** German and English have the same keys and placeholders, nothing is empty or untranslated, pages switch without a reload, times, catalog, roles, error texts and formats follow the language, reconciliation with the profile.
- **Accounts:** the registration hands over to "check your mailbox", login before confirmation offers to resend, confirmation, forgot password and reset pages (valid, used, incomplete links, server password rules), the local mailbox (links point into this app whatever address it runs under), the moderation page, and the route guards (team only, team skips the onboarding, mail links stay open).
- **Colors:** group colors reach the required contrast.

The packages have their own tests: `validation` (18), `ui` (26), `api-client` (11), `signalr-client` (9), `i18n` (6).

## End to end (48 tests, `apps/web/e2e`)

Every run starts a fresh database, the API and the web app by itself.

| Spec | Checked |
|---|---|
| `auth`, `onboarding` | Registration with confirmation through the local mailbox, login, logout, expired session, onboarding up to the waiting state, keyboard use |
| `account` | Register, open the local mailbox, confirm, log in; login before confirmation and resend; used links; forgot password, reset, old password refused, link works once; the moderation team decides a report against a group admin; axe on the new pages in both languages |
| `matching`, `matching-settings` | Placement into a group without a reload, changing interests and preferences later |
| `groups`, `groups-manage`, `groups-refill` | Group, roles, refilling small groups, leaving |
| `blocking`, `moderation`, `message-report` | Blocking, reporting, moderation decisions |
| `chat`, `direct` | Real time with several sessions, status, typing, unread counts, blocked message, lost access, private conversation |
| `message-edit-delete`, `replies-reactions`, `attachments` | Edit, delete, replies with quotes, live reactions, images and files |
| `organize`, `search` | Emoji, pinning, archive and return, search with Ctrl+K and jump to the message |
| `settings` | Read receipts and typing indicator in both directions, push in the browser (blocked state), service worker |
| `language` | Language choice, remembering it in browser and profile, English browsers, server error messages, catalog, times, axe in English |
| `00-phase4-ablauf`, `abnahme-phase-6`, `screenshots` | Full walkthroughs and screenshots (run on request) |

## Accessibility

The acceptance walkthrough checks 13 views in light, dark and phone width with axe (WCAG 2.1 A and AA): **0 violations**. Found and fixed along the way: labels that did not match the visible text (WCAG 2.5.3) and three group colors with too little contrast. The English login and registration are checked in `language.spec.ts` as well.

## Screenshots from the walkthrough

The acceptance walkthrough captures screenshots; here is a selection (German UI, all 13 images in [docs/abnahme/phase-6](docs/abnahme/phase-6/)):

| Chat (light) | Image viewer | Search hit |
|---|---|---|
| ![Chat, light](docs/abnahme/phase-6/01-chat-hell.png) | ![Image viewer](docs/abnahme/phase-6/02-bildansicht.png) | ![Search](docs/abnahme/phase-6/03-suche-treffer.png) |

| Settings | Chat (dark) | Chat (phone) |
|---|---|---|
| ![Settings](docs/abnahme/phase-6/05-einstellungen-hell.png) | ![Chat, dark](docs/abnahme/phase-6/07-chat-dunkel.png) | ![Chat on a phone](docs/abnahme/phase-6/12-chat-mobil.png) |

The English UI from the `language` test and the matching page:

| English: group with reasons | English: search | Matching |
|---|---|---|
| ![Group](docs/screenshots/readme/groups.png) | ![Search in English](docs/screenshots/readme/search.png) | ![Matching](docs/screenshots/matching-desktop-hell.png) |

## Running

Requirements and setup are in the [README](README.md). Backend and E2E tests need the environment variable `TEST_POSTGRES` (server, user and password **without** a database name).

```powershell
npm test               # web app and all packages (Vitest)
npm run typecheck      # TypeScript and vue-tsc
npm run lint           # ESLint
npm run test:backend   # xUnit against PostgreSQL, about 15 minutes
npm run test:e2e       # Playwright, starts API and web itself, about 5 minutes
```

On request: acceptance walkthrough with screenshots `$env:ABNAHME = '1'; npx playwright test abnahme-phase-6`.

**Note for Windows:** While the development API is running its files are locked, and `dotnet test` or `playwright test` cannot build. Either stop the API or build the backend into a separate folder (`dotnet build backend/Messenger.slnx -o backend/.build-tmp`, then `dotnet test backend/.build-tmp/Messenger.Tests.dll`).
