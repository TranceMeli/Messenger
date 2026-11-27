# ADR-005: Phase 5, Messaging, Entscheidungen und Plan

Status: Phase 5 abgeschlossen (2026-11-26). Alle Schritte 0 bis 8 sind umgesetzt und getestet

Umfang laut Prompt: Private Unterhaltungen, Gruppenchats, Nachrichten, Nachrichtenstatus, SignalR, Lesebestätigungen, Tippindikatoren, Chat-Liste.

## Entscheidungen (vom Nutzer)

| Thema | Entscheidung |
|---|---|
| Private 1:1-Chats | Nur über eine gemeinsame aktive Gruppe. Man schreibt Personen, mit denen man gerade eine Gruppe teilt und die einen nicht blockiert haben. Keine Kontaktanfragen. |
| Verlauf für neue Gruppenmitglieder | Ab dem Beitritt. Ältere Nachrichten bleiben verborgen. Wer austritt oder entfernt wird, verliert den Zugriff auf den Gruppenchat vollständig. |
| Nachrichten blockierter Personen in Gruppen | Für die blockierende Person eingeklappt mit „Anzeigen“. Die blockierte Person merkt nichts. |
| Lesebestätigungen in Gruppen | Der Absender sieht „Gelesen von n“ und per Antippen die Liste. In 1:1-Chats zwei Haken. Ein Schalter zum Abschalten kommt mit den Datenschutz-Einstellungen in Phase 6. |

## Entscheidungen (Vorschlag, bitte prüfen)

| Thema | Vorschlag und Begründung |
|---|---|
| Persistenz vor Echtzeit | Jede Nachricht wird zuerst gespeichert und per REST abrufbar. SignalR meldet nur Ereignisse. Der Prompt verlangt das (SignalR ist nicht die Datenquelle). |
| Reihenfolge und Synchronisierung | Pro Unterhaltung eine fortlaufende Nummer `Seq`. Clients laden mit `afterSeq` nach. Das ist die Grundlage für Phase 9 (cursorbasierte Synchronisierung, Offline). |
| Idempotentes Senden | Der Client vergibt eine `clientMessageId`. Dieselbe ID desselben Absenders erzeugt nie eine zweite Nachricht, auch bei Wiederholung nach Verbindungsabbruch. |
| Lese- und Zustellstatus | Pro Mitglied zwei Zeiger statt einer Zeile pro Nachricht: `LastDeliveredSeq` und `LastReadSeq`. Das ist billig und passt zum Cursor-Modell. Status einer Nachricht: Gesendet (gespeichert), Zugestellt, Gelesen. |
| Gruppenchat | Genau eine Unterhaltung pro Gruppe. Zugriff ergibt sich aus der aktiven Gruppenmitgliedschaft und `JoinedAt`, es gibt keine zweite Mitgliederliste, die auseinanderlaufen könnte. |
| Stummschalten | Gruppenchat nutzt das vorhandene `GroupMember.IsMuted`. 1:1-Chats bekommen einen eigenen Schalter. |
| 1:1 nach Ende der Voraussetzung | Teilen beide keine Gruppe mehr oder hat jemand blockiert, wird die Unterhaltung schreibgeschützt. Der Verlauf bleibt lesbar. Gesendet wird mit derselben, neutralen Fehlermeldung abgelehnt, damit eine Blockade nicht verraten wird. |
| Zugriff in Echtzeit entziehen | Austritt, Entfernung und Blockade beenden auch laufende SignalR-Verbindungen für diese Unterhaltung, sonst läse jemand mit dem offenen Tab weiter mit. |
| Tippindikator | Flüchtig, nicht gespeichert, auf einen Hinweis alle paar Sekunden begrenzt. Läuft nur über SignalR. |
| Schutz vor Missbrauch | Nachrichtenlänge höchstens 4000 Zeichen, leere Nachrichten abgelehnt, Rate Limit pro Nutzer (Standard 30 pro Minute, konfigurierbar). Text wird nicht als HTML gerendert. |
| Meldungen zu Nachrichten | Eine Meldung kann eine Nachricht nennen. Der Text wird zum Meldezeitpunkt als Kopie gespeichert, damit späteres Bearbeiten oder Löschen (Phase 6) keine Beweise vernichtet. Moderatoren sehen den Auszug. |
| Inaktivität von Gruppen | Wird jetzt möglich, weil Nachrichten ein Signal liefern. `LastActivityAt` wird bei jeder Nachricht gesetzt. Nach `Groups:InactiveAfterDays` (Standard 30) markiert ein Hintergrundjob die Gruppe als `Inactive`, die nächste Nachricht macht sie wieder `Active`. Die Markierung ist nur eine Anzeige („ruhig“). Das Matching füllt Inaktive Gruppen weiterhin auf. |
| Schreibende Moderation | Moderatoren können Nachrichten in Phase 5 noch nicht löschen. Das kommt mit Bearbeiten und Löschen in Phase 6 (umgesetzt, siehe [ADR-007](ADR-007-phase-6-chat-funktionen.md)). |

## Datenmodell

- `Conversations`: Id, Typ (`Group`, `Direct`), GroupId (eindeutig, nur bei Gruppenchats), UserA und UserB (nur bei 1:1, immer sortiert, damit das Paar eindeutig ist), CreatedAt, LastMessageAt, LastSeq.
- `ConversationMembers`: ConversationId, UserId, LastDeliveredSeq, LastReadSeq, IsMuted (nur 1:1). Wird bei Bedarf angelegt. Für Gruppenchats enthält es nur die Zeiger, nicht die Berechtigung.
- `Messages`: Id, ConversationId, SenderId, Seq (eindeutig je Unterhaltung), ClientMessageId (eindeutig je Absender), Body, CreatedAt.
- `UserReports` bekommt `MessageId` (optional) und `MessageExcerpt`.
- Bestehende Gruppen bekommen ihre Unterhaltung beim ersten Zugriff (Anlegen ist idempotent, eindeutiger Index auf GroupId). Neue Gruppen legen sie beim Erstellen an.

## Schnittstellen

REST (maßgebliche Datenquelle):

- `GET /api/conversations`: Chat-Liste mit letzter Nachricht, Ungelesen-Zähler, Stummschaltung, Schreibschutz.
- `GET /api/conversations/{id}/messages?before=&afterSeq=&limit=`: Verlauf (rückwärts blättern) und Nachladen (vorwärts).
- `POST /api/conversations/{id}/messages` mit `clientMessageId` und `body`.
- `POST /api/conversations/{id}/read` und `/delivered` mit `upToSeq`.
- `POST /api/conversations/direct` mit `userId`: legt die 1:1-Unterhaltung an oder liefert die vorhandene.

SignalR (`/hubs/chat`, Anmeldung per Access Token): Ereignisse `MessageCreated`, `StatusChanged`, `Typing`, `ConversationChanged`. Der Server entscheidet, welchen Unterhaltungen eine Verbindung beitritt, der Client kann sich keine fremde auswählen.

Alle Endpunkte antworten für Nicht-Beteiligte mit 404 (wie bei Gruppen).

## Plan

Jeder Schritt endet mit Tests und einer Freigabe, bevor der nächste beginnt.

### Schritt 0: Mockups prüfen und ergänzen
Umgesetzt (2026-11-26) nach dem Leitfaden „Gutes UI/UX in Messengern“. Neue und überarbeitete Boards in `project/canvas.json`:

| Board | Inhalt |
|---|---|
| 3 Chat-Liste (hell), 14 (dunkel) | Filter „Alle, Ungelesen, Gruppen, Privat“ oben, Ungelesen-Zähler, Stummschaltung (Symbol und Text), „Entwurf:“, „schreibt …“, „Ruhig“-Markierung, Status-Haken in der Vorschau |
| 4 Gruppenchat (hell), 5 (dunkel) | Nachrichten gruppiert, Datumstrenner, „Neue Nachrichten“-Trenner, „Nach unten (3)“, Status je Nachricht, „Gelesen von 5“, eingeklappte Nachricht einer blockierten Person, Tippindikator, wachsendes Eingabefeld |
| 12 Privater Chat | Zwei Haken, Kontext „Ihr kennt euch aus …“, Tippindikator |
| 13 Schreibgeschützt | Verlauf lesbar, Eingabe ersetzt durch neutralen Hinweis |
| 15 Zustände | Laden (Skelett statt Sprung), leerer Chat mit Hinweis „ab deinem Beitritt“, Offline mit Wiederverbinden, Fehler mit „Erneut versuchen“, fehlgeschlagene Nachricht mit „Erneut senden“ |
| 16 Sheets | „Gelesen von 5“ mit Liste, „Nachricht melden“ mit Textauszug |

Adaptive Layouts nach dem zweiten Teil des Leitfadens („Web, Desktop und Mobil“):

| Board | Inhalt |
|---|---|
| 11 Desktop (Tauri), 21 dunkel | Drei Spalten: Navigationsleiste, Chat-Liste mit Suche (Strg K), Chat, Detailpanel mit Gruppeninfo, Mitgliedern, „Warum du hier bist“, Stummschalten und Verlassen. Aktionen beim Hover (Kopieren, Melden, Mehr), Hinweis „Enter sendet · Umschalt+Enter neue Zeile“ |
| 17 Web im Browser | Zwei Spalten, URL `/chat/{id}`, Tab-Titel „(3) Pixel & Pinsel · WeeOo“ mit Ungelesenen |
| 18 Tablet (Medium) | Liste und Chat, Details als Overlay |
| 19 Kontextmenü und Tastenkürzel | Menü für fremde und eigene Nachrichten (gleiche Reihenfolge überall), Tastenkürzel |
| 20 Adaptive Layouts | Compact, Medium, Expanded mit Show and hide, Levitate, Reflow |

Mobile Boards haben jetzt Statusleiste und Home-Anzeige als Safe Areas. Breakpoints: Compact bis 599, Medium 600 bis 839, Expanded ab 840. Diese Werte gelten später auch für das Frontend (Schritt 5).

Status einer Nachricht immer mit Symbol und Text (Wird gesendet, Gesendet, Zugestellt, Gelesen, Nicht gesendet), nie nur über Farbe. Alle Touchziele mindestens 44 px.

Bewusst nicht gezeigt, weil spätere Phasen: Anhänge, Sprachnachrichten, Reaktionen, Antworten, Bearbeiten, Pins, Archiv, Präsenz („online“). Die früheren Entwürfe dazu im Gruppenchat sind entfallen. Die alten Boards liegen nicht im Repository, die neuen werden mit `project/` eingecheckt, sobald der Ordner aufgenommen wird.

### Schritt 1: Datenmodell und Zugriff
- Tabellen und Migration, Rechteprüfer für Unterhaltungen (`IConversationAuthorizer`), der auf `IGroupAuthorizer` und die Blockliste aufbaut.
- Gruppenchat entsteht mit der Gruppe, vorhandene Gruppen werden beim ersten Zugriff versorgt.
- Tests für den Zugriff: Mitglied, Fremde, Ausgetretene, Entfernte, Verlauf ab Beitritt.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md): Tabellen `Conversations`, `ConversationMembers`, `Messages` mit Prüfregel und eindeutigen Indizes, `IConversationAuthorizer` und `IConversationProvisioner`. Der Matching-Lauf legt den Gruppenchat mit der Gruppe an. Die Versorgung älterer Gruppen übernimmt die Chat-Liste (Schritt 3), sie ist dort vorzusehen.

### Schritt 2: Nachrichten senden und laden (REST)
- Senden mit Idempotenz, `Seq`, Validierung und Rate Limit. Verlauf blättern und nachladen.
- Parallele Sendungen ergeben lückenlose, eindeutige `Seq`.
- Jede Nachricht setzt `LastActivityAt` der Gruppe.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md). Zusätzlich zum Plan: `GET /api/groups/{id}/conversation` liefert den Chat einer Gruppe und legt ihn bei älteren Gruppen an. Die Chat-Liste in Schritt 3 muss dasselbe für alle Gruppen des Nutzers tun.

### Schritt 3: Chat-Liste, Ungelesen, Lese- und Zustellstatus
- Chat-Liste mit letztem Eintrag und Ungelesen-Zähler. Lese- und Zustellzeiger.
- Status pro Nachricht für den Absender: 1:1 Gesendet, Zugestellt, Gelesen. In Gruppen Anzahl und Liste der Lesenden.
- Der Zeiger wandert nur vorwärts, Wiederholungen ändern nichts.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md). Abweichungen vom Plan: Die Zeiger werden atomar mit `max(alt, neu)` gesetzt (ein Test hat sonst einen verlorenen Schreibzugriff gezeigt). Wer den Absender blockiert hat, zählt nicht als Empfänger. Es gibt keine Zeitstempel pro Leser, die Liste „Gelesen von“ zeigt Namen ohne Uhrzeit.

### Schritt 4: SignalR
- Hub mit Anmeldung, serverseitiger Zuordnung zu Unterhaltungen und den vier Ereignissen. Tippindikator mit Begrenzung.
- Austritt, Entfernung und Blockade entziehen laufenden Verbindungen den Zugriff.
- Tests mit echten Hub-Verbindungen in der Testumgebung, auch für „fremder Client bekommt nichts“.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md). Abweichung vom Plan: Es gibt keine SignalR-Gruppen pro Unterhaltung. Ereignisse gehen an Nutzer, und die Empfänger werden bei jedem Ereignis neu aus der Datenbank bestimmt. Das löst „Zugriff in Echtzeit entziehen“ von selbst und vermeidet eine zweite, veraltbare Teilnehmerliste. Offen: ein Backplane für mehrere API-Instanzen.

### Schritt 5: Frontend Chat
- Paket `signalr-client` und Chat-Store. Chat-Liste, Chatansicht, Eingabe, Statusanzeige, Tippen, eingeklappte Nachrichten blockierter Personen, Wiederverbinden mit Nachladen über `afterSeq`.
- Barrierefrei: Live-Region für neue Nachrichten, Status nie nur über Farbe, Tastaturbedienung.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md). Zusätzlich: `ConversationSummary.lastReadSeq` (für den Trenner „Neue Nachrichten“), Vite-Proxy für `/hubs` mit WebSocket. Bewusst weggelassen: Emoji-Knopf, Suche, Kontextmenü auf Nachrichten (Phase 6). Das Gruppeninfo-Panel erscheint erst ab 1200 px.

### Schritt 6: Private Unterhaltungen
- „Nachricht schreiben“ in der Mitgliederliste, Anlegen oder Öffnen der 1:1-Unterhaltung.
- Schreibschutz, wenn die Voraussetzung entfällt. Neutrale Fehlermeldung.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md). Zusätzlich zum Plan: `Conversations.InitiatorId` (leere Unterhaltungen sieht nur, wer sie eröffnet hat) und `sharedGroupName` für den Kontext. Beim Test der Oberfläche fielen zwei Fehler auf und sind behoben: Der Trenner „Neue Nachrichten“ erschien auch für Nachrichten, die erst eintrafen, während man hinsah, und der „schreibt …“-Hinweis blieb in nicht geöffneten Chats bis zu 5 Sekunden nach der Nachricht stehen.

### Schritt 7: Meldungen zu Nachrichten und Inaktivität
- „Nachricht melden“ mit Kopie des Textes, Anzeige in der Moderationsansicht.
- Inaktivitätsjob und Markierung „ruhig“ in „Meine Gruppen“ und Chat-Liste.
- Umgesetzt (2026-11-26), Einzelheiten in [messaging.md](../architecture/messaging.md). Entscheidung zu privaten Nachrichten: Sie lassen sich melden und gehen an die Moderation einer gemeinsamen Gruppe, damit Belästigung im privaten Chat nicht folgenlos bleibt. Die meldende Person sieht vorher, wer die Nachricht bekommt, und teilt nur diese Nachricht. Das ist bewusst offen für Einspruch: Wer das nicht will, kann es auf Gruppennachrichten beschränken. Änderung gegenüber dem Plan: Ruhige Gruppen werden weiter aufgefüllt, ein Beitritt gilt als Aktivität. Dadurch musste ein früherer Test („Inaktive Gruppen nehmen niemanden auf“) umgedreht werden.

### Schritt 8: Abschluss
Browser-Test mit mehreren Sitzungen (senden, Echtzeit, gelesen, Tippen, Austritt entzieht Zugriff, blockierte Nachricht eingeklappt), Dokumentation, UML und ADR-Abschluss.
- Umgesetzt (2026-11-26): Die Browser-Tests mit mehreren Sitzungen liegen in `chat.spec.ts` (Echtzeit, Status, Tippen, Ungelesen, Fehler beim Senden, blockierte Nachricht, Zugriff weg, Compact), `direct.spec.ts` (private Unterhaltung, Sichtbarkeit, Schreibschutz) und `message-report.spec.ts` (Menü, Meldung, Moderation). UML-Abschnitte 17 bis 22 in [uml-diagramme.md](../architecture/uml-diagramme.md), README und `docker/nginx.conf` (WebSocket für `/hubs/`, ungetestet).

### Bekannte Grenzen am Ende von Phase 5

- **Mehrere API-Instanzen** brauchen für SignalR einen gemeinsamen Backplane (zum Beispiel Redis) und eine verteilte Sperre für Matching, Austritt und Senden.
- **Keine Zeitstempel pro Leser.** „Gelesen von“ zeigt Namen ohne Uhrzeit.
- **Der Verlauf lässt sich nicht durchsuchen**, Nachrichten nicht bearbeiten oder löschen, auch nicht durch Moderatoren. Das kommt mit Phase 6.
- **Emoji-Knopf, Anhänge, Push und Online-Status** fehlen (Phase 6).
- **Moderation privater Nachrichten** liegt bei der Moderation einer gemeinsamen Gruppe. Meldungen gegen Admins entscheidet erst ein App-weites Team.
- **Docker-Dateien** sind weiter ungetestet, auch die neue WebSocket-Weiterleitung.

## Nicht Teil dieser Phase

Medien und Anhänge, Push-Benachrichtigungen, Suche, Archiv, Angeheftete Unterhaltungen, Reaktionen, Antworten, Bearbeiten und Löschen, Weiterleiten, Präsenz („online“), Datenschutz-Einstellungen, Ende-zu-Ende-Verschlüsselung (Phase 10). Die Daten sind so geschnitten, dass sich das später ergänzen lässt, ohne Nachrichten umzubauen.

## Offene Punkte aus früheren Phasen, die mitlaufen

Meldungen gegen Admins kann erst ein App-weites Team entscheiden (Phase 4).
