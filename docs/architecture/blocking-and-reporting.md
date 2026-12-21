# Blockieren und Melden

Zwei getrennte Werkzeuge. Blockieren schützt die eigene Person und wirkt sofort im Matching. Melden geht an die Moderation einer Gruppe, die verwarnt, entfernt oder abweist.

## Endpunkte

| Endpunkt | Wer | Antwort |
|---|---|---|
| `GET /api/blocks` | angemeldet | eigene Blockliste |
| `PUT /api/blocks/{userId}` | Person aus einer gemeinsamen aktiven Gruppe | 204, wiederholbar. 404 sonst, 400 bei sich selbst |
| `DELETE /api/blocks/{userId}` | die blockierende Person | 204, auch wenn es keine Blockade gibt |
| `POST /api/groups/{id}/members/{userId}/report` mit `{ reason, details }` | aktives Mitglied (`ReportMember`) | 204. 404 für Fremde und Nicht-Mitglieder, 409 bei offener Meldung, 429 bei zu vielen |

Gründe: `Spam`, `Harassment`, `HateSpeech`, `InappropriateContent`, `Other`. Der Text ist freiwillig und höchstens 500 Zeichen lang.

## Regeln

- **Keine Nutzersuche über Blockaden.** Blockieren geht nur gegen Menschen, mit denen man gerade eine aktive Gruppe teilt. Für alle anderen antwortet die API wie bei einer unbekannten ID (404).
- **Blockade wirkt in beide Richtungen im Matching.** Die Engine bekommt pro Nutzer `BlockedUserIds` (selbst blockiert und von anderen blockiert). Sie prüft beim Einsortieren in bestehende Gruppen (`Match`) und beim Bilden neuer Gruppen (`ProposeGroups`) mit `ConflictsWith`. Reicht der Pool nur mit einem blockierten Paar, entsteht keine Gruppe.
- **Bestehende Gruppen bleiben.** Wer eine gemeinsame Gruppe meiden will, verlässt sie selbst. Das System wirft niemanden hinaus.
- **Eine offene Meldung pro Fall.** Pro Melder, gemeldeter Person und Gruppe gibt es höchstens eine offene Meldung (eindeutiger Index mit Filter auf `Open`). Erst nach der Entscheidung ist eine neue möglich.
- **Schutz vor Missbrauch.** Meldungen sind pro angemeldetem Nutzer begrenzt (`RateLimiting:ReportPermitLimit`, Standard 10 pro `ReportWindowSeconds`, Standard 3600). Gezählt wird pro Nutzer, nicht pro IP. Der Rate Limiter läuft deshalb nach der Authentifizierung.
- **Die gemeldete Person erfährt nichts.** Weder Melder noch Wortlaut tauchen in einer ihrer Antworten auf.

## Tabellen

`UserBlocks` (Blockierende, Blockierte, Zeitpunkt, eindeutig pro Paar) und `UserReports` (Melder, Gemeldete, Gruppe, Grund, Text, Status `Open`/`Reviewed`/`Closed`, Zeitpunkt).

## Moderation

| Endpunkt | Wer | Antwort |
|---|---|---|
| `GET /api/groups/{id}/reports` | Moderatoren und Admins (`ViewReports`) | Meldungen, offene zuerst, mit Melder, Text und `canAct` |
| `POST /api/groups/{id}/reports/{reportId}/decision` mit `{ action, note }` | Moderatoren und Admins (`ResolveReports`) | 204. `action`: `Warn`, `Remove`, `Dismiss` |
| `GET /api/notices` | angemeldet | ungelesene Hinweise für die eigene Person |
| `POST /api/notices/{id}/acknowledge` | die betroffene Person | 204, wiederholbar |

Regeln:

- **Rangfolge.** Verwarnen und Entfernen gehen nur gegen eine niedrigere Rolle (Moderator gegen Mitglied, Admin gegen beide). Gegen einen Admin kann ein Moderator die Meldung nur abweisen. Meldungen gegen Admins entscheidet das **Moderationsteam der App** (ADR-010): Rolle `IsAppModerator` aus der Konfiguration `Account:AppModeratorEmails`, Seite `/moderation`, Endpunkte `GET /api/moderation/app-reports` und `POST …/{id}/decision`. Das Team sieht nur Meldungen gegen aktive Admins, wer beteiligt ist entscheidet nicht mit, alle anderen bekommen 404. Wird ein Admin entfernt, rückt die Nachfolge wie beim Austritt auf.
- **Befangenheit.** Wer selbst gemeldet hat oder gemeldet wurde, entscheidet nicht mit (403).
- **Einmal entscheiden.** Eine entschiedene Meldung lässt sich nicht erneut entscheiden (409). Parallele Entscheidungen gelingen genau einmal.
- **Person schon weg.** Verwarnen oder Entfernen einer Person, die die Gruppe verlassen hat, ergibt 409. Abweisen geht immer.
- **Entfernen.** Status `Removed`, `LeftAt`, Historie `Removed`. Das Matching ordnet die Gruppe der Person nie wieder zu (wie bei Austritt). Weitere offene Meldungen gegen sie in dieser Gruppe werden mit geschlossen, ohne zweiten Hinweis.
- **Hinweis für Betroffene.** Nur bei Verwarnung und Entfernung. Er nennt Art der Entscheidung und Gruppe, nie Melder, Meldungstext oder interne Notiz. Eine Abweisung bleibt für die gemeldete Person unsichtbar.
- **Protokoll.** Jede Entscheidung ist eine Zeile in `ModerationActions` (Entscheidender, Ziel, Art, interne Notiz, Zeitpunkt) und steht im Log. Das Bestätigen eines Hinweises ändert nur `AcknowledgedAt`.
- **Status.** Entschiedene Meldungen haben den Status `Closed`. `Reviewed` ist für eine spätere Zwischenstufe reserviert, etwa eine Übergabe an ein App-weites Team.
