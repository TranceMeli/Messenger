# Unterhaltungen und Nachrichten

Grundlage für den Chat (Phase 5). Stand: Datenmodell, Zugriffsprüfung, Senden, Verlauf, Chat-Liste, Lese- und Zustellstatus (REST). Echtzeit (SignalR), siehe [ADR-005](../decisions/ADR-005-phase-5-messaging.md).

## Tabellen

| Tabelle | Inhalt |
|---|---|
| `Conversations` | Typ `Group` oder `Direct`, bei Gruppen die `GroupId`, bei privaten Chats zwei sortierte Personen (`UserAId < UserBId`), `LastSeq`, `LastMessageAt` |
| `ConversationMembers` | Pro Nutzer `LastDeliveredSeq`, `LastReadSeq`, `IsMuted` (nur privat). Entsteht bei Bedarf und gibt kein Recht |
| `Messages` | `Seq` (fortlaufend je Unterhaltung), `ClientMessageId`, `SenderId`, `Body` (höchstens 4000 Zeichen), `CreatedAt` |

Die Datenbank erzwingt:

- Eine Unterhaltung ist entweder Gruppenchat (nur `GroupId`) oder privat (zwei verschiedene, sortierte Personen), nie beides (Prüfregel `CK_Conversations_Shape`).
- Pro Gruppe genau ein Chat, pro Paar genau eine Unterhaltung (eindeutige Indizes).
- `Seq` ist je Unterhaltung eindeutig. Dieselbe `ClientMessageId` desselben Absenders kann nicht zweimal vorkommen.

Das Paar wird mit `Conversation.Sorted` sortiert. Die Methode vergleicht wie die Datenbank (Text, Zeichen für Zeichen). Ein Vergleich mit `Guid.CompareTo` hätte eine andere Reihenfolge und die Prüfregel verletzt.

## Zugriff

`IConversationAuthorizer` ist die einzige Stelle für „darf lesen“ und „darf schreiben“.

| Fall | Lesen | Schreiben |
|---|---|---|
| Gruppenchat, aktives Mitglied | ja, ab dem Beitritt (`VisibleFrom = JoinedAt`) | ja |
| Gruppenchat, ausgetreten oder entfernt | nein (404) | nein (404) |
| Privat, beide teilen eine aktive Gruppe, niemand blockiert | ja, ganzer Verlauf | ja |
| Privat, keine gemeinsame Gruppe mehr oder Blockade in einer Richtung | ja, ganzer Verlauf | nein (403, neutrale Meldung) |
| Fremde, unbekannte ID | nein (404, gleiche Antwort) | nein (404) |

Wichtig:

- Es gibt keine eigene Mitgliederliste für Gruppenchats. Der Zugriff folgt aus `GroupMembers`. Sie kann deshalb nicht auseinanderlaufen, und ein Austritt oder eine Entfernung wirkt sofort.
- Blockaden schneiden niemanden vom Gruppenchat ab. Dort wirken sie später nur auf die Anzeige (eingeklappte Nachrichten).
- Die Ablehnung des Schreibens in privaten Unterhaltungen ist für „Gruppe weggefallen“ und „blockiert“ identisch, damit eine Blockade nicht verraten wird.

## Bereitstellung

`IConversationProvisioner` legt Unterhaltungen idempotent an. Der Matching-Lauf legt den Gruppenchat in derselben Transaktion wie die Gruppe an. Ältere Gruppen bekommen ihn beim ersten Zugriff (Chat-Liste). Gleichzeitige Aufrufe führen dank der eindeutigen Indizes nicht zu Dubletten.

## Senden und Verlauf (REST)

| Endpunkt | Zweck | Antwort |
|---|---|---|
| `GET /api/groups/{id}/conversation` | Chat der Gruppe finden (legt ihn bei älteren Gruppen an) | 200 mit `conversationId`, 404 für Nicht-Mitglieder |
| `POST /api/conversations/{id}/messages` mit `{ clientMessageId, body }` | Nachricht senden | 201 beim Speichern, 200 bei Wiederholung derselben ID, 400, 403 (privat schreibgeschützt), 404, 409, 429 |
| `GET /api/conversations/{id}/messages?before=&afterSeq=&limit=` | Verlauf | 200 mit `messages` (aufsteigend), `hasMore`, `lastSeq` |

Regeln:

- **Nummern.** Jede Nachricht bekommt die nächste `Seq` der Unterhaltung, ohne Lücken. Gesendet wird pro Unterhaltung nacheinander. Der eindeutige Index fängt den Wettlauf zwischen mehreren Instanzen ab, das Senden wiederholt sich dann bis zu dreimal.
- **Idempotent.** Dieselbe `clientMessageId` desselben Absenders liefert die gespeicherte Nachricht (Status 200, ursprünglicher Text), nie eine zweite. Dieselbe ID in einer anderen Unterhaltung ergibt 409. Dieselbe ID verschiedener Absender ist erlaubt.
- **Text.** Rand-Leerzeichen werden entfernt, Zeilenumbrüche bleiben. Leer und länger als 4000 Zeichen (nach dem Entfernen) wird abgelehnt. Der Server speichert reinen Text und ändert ihn nicht. Die Oberfläche darf ihn nie als HTML ausgeben.
- **Begrenzung.** `RateLimiting:MessagePermitLimit` (Standard 30) pro `MessageWindowSeconds` (Standard 60), gezählt pro Nutzer. Wiederholungen zählen mit.
- **Blättern.** Ohne Angabe die neuesten Nachrichten. `before=n` liefert ältere (Blättern nach oben), `afterSeq=n` neuere (Nachladen nach einer Pause, Grundlage der späteren Synchronisierung). Beides zugleich ergibt 400. Seitengröße Standard 50, höchstens 100.
- **Verlauf ab Beitritt.** In Gruppenchats sieht jeder nur Nachrichten ab seinem Beitritt, auch beim Blättern und Nachladen.
- **Blockierte Absender.** `senderBlockedByMe` ist für die blockierende Person gesetzt, der Text wird mitgeliefert, damit „Anzeigen“ ohne weiteren Aufruf geht. Die blockierte Person sieht nichts davon.
- **Eigene Nachrichten.** `clientMessageId` kommt nur bei eigenen Nachrichten zurück, damit der Client seine vorläufige Nachricht zuordnet.
- **Gruppenaktivität.** Jede Nachricht setzt `LastActivityAt` der Gruppe und macht eine ruhige Gruppe (`Inactive`) wieder `Active`.

Bekannte Grenze: Die Sperre pro Unterhaltung liegt im Speicher einer Instanz und wächst mit der Zahl der Unterhaltungen. Für den MVP genügt das, bei mehreren Instanzen trägt der eindeutige Index.

## Chat-Liste, Ungelesen und Status

| Endpunkt | Zweck | Antwort |
|---|---|---|
| `GET /api/conversations` | Chat-Liste: alle Gruppenchats und privaten Unterhaltungen, zuletzt aktive zuerst | `conversations` und `totalUnread` |
| `POST /api/conversations/{id}/read` mit `{ upToSeq }` | Gelesen bis (zieht „zugestellt“ mit) | 204 |
| `POST /api/conversations/{id}/delivered` mit `{ upToSeq }` | Zugestellt bis | 204 |
| `GET /api/conversations/{id}/messages/{seq}/receipts` | Wer hat meine Nachricht gelesen oder erhalten | `readBy`, `deliveredOnly`, `pendingCount` (nur für den Absender, sonst 404) |
| `PUT /api/conversations/{id}/mute` mit `{ muted }` | Stummschalten | 204 |

Regeln:

- **Zeiger statt Zeilen.** Pro Nutzer und Unterhaltung gibt es `LastDeliveredSeq` und `LastReadSeq`. Sie wandern nur vorwärts, höchstens bis zur letzten Nachricht, und werden direkt in der Datenbank als `max(alt, neu)` gesetzt. Ein Lesen-bis-3 kann deshalb ein gleichzeitiges Lesen-bis-5 nie überschreiben.
- **Abruf gilt als Zustellung.** Wer den Verlauf oder die Chat-Liste lädt, hat die Nachrichten erhalten. Beides setzt den Zustellzeiger, damit REST-Clients ohne Echtzeit korrekte Haken bekommen. Mit SignalR (Schritt 4) kommt die Zustellung zusätzlich beim Eintreffen.
- **Ungelesen.** Nachrichten anderer mit `Seq` über dem Lesezeiger, in Gruppen nur ab dem Beitritt. Nachrichten blockierter Personen zählen nicht, die Vorschau markiert sie mit `senderBlockedByMe`. `totalUnread` (für das Badge) lässt stummgeschaltete Unterhaltungen aus.
- **Status einer eigenen Nachricht.** `Sent` (gespeichert), `Delivered` (bei allen Empfängern angekommen), `Read` (von allen gelesen), dazu `readCount` und `recipientCount` für „Gelesen von n“. Der Status folgt dem langsamsten Empfänger.
- **Wer Empfänger ist.** In Gruppen alle aktiven Mitglieder außer dem Absender, die schon Mitglied waren, als die Nachricht gesendet wurde. In privaten Unterhaltungen die andere Person. Wer den Absender blockiert hat, zählt nicht mit und taucht auch nicht in den Lesebestätigungen auf. So verrät weder sein Leseverhalten noch das Fehlen etwas über die Blockade.
- **Keine Uhrzeiten pro Leser.** Es gibt nur Zeiger, keine Zeitstempel je Nachricht und Leser. Die Liste „Gelesen von“ zeigt deshalb Namen ohne Zeit (das Mockup zeigte Zeiten, das ist anzupassen).
- **Stummschalten.** Gruppenchats teilen sich die Stummschaltung mit der Gruppe (`GroupMember.IsMuted`), private Unterhaltungen haben sie in `ConversationMembers`. Auch eine schreibgeschützte Unterhaltung lässt sich als gelesen markieren und stummschalten.
- **Gruppenchats entstehen bei Bedarf.** Die Chat-Liste legt fehlende Gruppenchats für ältere Gruppen an.

## Echtzeit (SignalR)

Hub unter `/hubs/chat`. SignalR ist nicht die Datenquelle: Gespeichert und abgefragt wird über REST, der Hub meldet nur, dass sich etwas geändert hat.

**Anmeldung.** Das Access Token kommt beim Verbinden als Query-Parameter `access_token` (WebSockets können keinen Header senden). Der Parameter gilt nur für Pfade unter `/hubs`, auf allen anderen Endpunkten wird er ignoriert, damit Tokens nicht in Zugriffsprotokollen landen. Der Server schließt die Verbindung, wenn das Token abläuft (`CloseOnAuthenticationExpiration`). Der Client verbindet sich dann mit einem frischen Token neu und lädt über `afterSeq` nach, was er verpasst hat.

**Zielgruppen werden bei jedem Ereignis neu bestimmt.** Es gibt keine Gruppen, denen sich ein Client anschließt. Ein Ereignis geht an Nutzer (alle ihre Geräte), und die Empfänger kommen jedes Mal frisch aus der Datenbank (aktive Mitglieder, Blockaden). Wer austritt, entfernt oder blockiert wird, bekommt deshalb im selben Moment nichts mehr, auch mit offener Verbindung. Eine veraltete Teilnehmerliste gibt es nicht.

| Ereignis | Empfänger | Inhalt |
|---|---|---|
| `MessageCreated` | alle aktiven Mitglieder, auch die anderen Geräte des Absenders | `conversationId`, `messageId`, `seq`, `senderId`, `senderName`, `body`, `createdAt` |
| `StatusChanged` | nur die Absender der betroffenen Nachrichten, ohne Absender, die der Leser blockiert hat | `conversationId`, `readerId`, `deliveredSeq`, `readSeq` |
| `Typing` | alle anderen, die Schreiben dürfen und den Tippenden nicht blockiert haben | `conversationId`, `userId`, `displayName` |
| `ConversationChanged` | je nach Grund | `conversationId`, `groupId`, `reason` |

Gründe von `ConversationChanged`: `Joined` (neu in einer Gruppe), `Revoked` (Zugriff weg durch Austritt oder Entfernung), `MembersChanged` (Mitglieder deiner Gruppe haben sich geändert), `WritingChanged` (private Unterhaltung anders beschreibbar, nur an die blockierende Person). Der Client lädt dann die Chat-Liste neu.

Die Ereignisse sind neutral, für alle Empfänger gleich. „Von mir“, „blockiert“ und die `clientMessageId` leitet der Client selbst ab oder holt sie per REST.

**Hub-Methoden.**

- `Typing(conversationId)`: wird nur weitergegeben, wenn der Nutzer dort schreiben darf, und höchstens alle 2 Sekunden je Person und Unterhaltung. Die Antwort `true` oder `false` sagt, ob etwas gesendet wurde. Fehlerdetails gibt es bewusst keine.
- `MarkDelivered(conversationId, upToSeq)`: speichert den Zustellzeiger und löst `StatusChanged` aus.

Gelesen wird weiterhin per REST (`POST …/read`).

**Auslöser.** Nachricht gespeichert (nur beim ersten Speichern, nicht bei Wiederholung), Zeiger verändert (nur bei echter Änderung), Austritt, Entfernung durch die Moderation, Zuordnung durch den Matching-Lauf (nach dem Speichern), Blockade gesetzt oder aufgehoben.

**Hinweise.** Der Matching-Lauf meldet jedem Neuzugang `Joined`, wer in derselben Runde später dazukommt, hört vorher `MembersChanged` der anderen. Das ist gewollt und harmlos, der Client lädt die Liste ohnehin neu. Mehrere API-Instanzen bräuchten für SignalR einen gemeinsamen Backplane (zum Beispiel Redis). Das ist für den MVP nicht eingerichtet.

## Frontend

Der Chat liegt in `apps/web` (Store `stores/chat.ts`, Komponenten unter `components/chat/`, Seite `ChatsView`) und im Paket `packages/signalr-client` (Verbindung zum Hub). Die Routen sind `/chats` (Liste) und `/chat/{id}` (Chat). Jeder Chat hat damit eine eigene, teilbare URL.

**Layout.** Breakpoints wie in den Mockups: Compact bis 599 (Liste oder Chat, mit Zurück-Pfeil), Medium ab 600 (Liste und Chat nebeneinander), Large ab 1200 (zusätzlich das Gruppeninfo-Panel). Die Chat-Seite nutzt die ganze Fensterhöhe (`fullBleed` in der Route). Der Tab-Titel zeigt Ungelesene: „(3) Chats · WeeOo“, in der Navigation steht ein Zähler ohne stummgeschaltete Unterhaltungen.

**Senden.** Eine Nachricht erscheint sofort als „Wird gesendet …“ und wird beim Bestätigen durch die gespeicherte ersetzt. Scheitert das Senden, bleibt sie sichtbar mit der Ursache, „Erneut senden“ und „Verwerfen“. Das Wiederholen nutzt dieselbe `clientMessageId`, deshalb entsteht auch dann keine zweite Nachricht, wenn die erste doch angekommen war. Enter sendet, Umschalt+Enter macht eine neue Zeile, während einer IME-Eingabe sendet Enter nicht. Entwürfe liegen pro Unterhaltung im `sessionStorage` des Tabs und werden beim Abmelden gelöscht.

**Verlauf.** Beim Öffnen werden die neuesten 50 Nachrichten geladen, beim Hochscrollen die älteren (die Position bleibt stehen). Der Verlauf springt zum Trenner „Neue Nachrichten“, sonst ans Ende. Steht man unten, bleibt man bei neuen Nachrichten unten, sonst erscheint „Nach unten (n)“. Gelesen markiert wird nur, was man sieht: Tab im Vordergrund und Verlauf unten.

**Echtzeit.** Der Store hält die Verbindung, solange jemand angemeldet ist. Eine Nachricht, die direkt an die bekannte anschließt, wird angehängt. Bei einer Lücke, bei eigenen Nachrichten anderer Geräte und nach jedem Wiederverbinden holt `afterSeq` nach, was fehlt. Der Status eigener Nachrichten wird nach einem `StatusChanged` frisch geladen. Tippen wird alle 3 Sekunden gemeldet und 5 Sekunden angezeigt.

**Anzeige.** Nachrichtentext wird immer als Text ausgegeben, nie als HTML. Status steht mit Symbol und Wort (nie nur Farbe). Nachrichten blockierter Personen sind eingeklappt mit „Anzeigen“, ihr Text taucht weder in der Liste noch im Zähler auf. Der Verlauf ist eine Live-Region (`role="log"`), alle Bedienelemente sind mindestens 44 px hoch.

**Gegenüber den Mockups.** Das Gruppeninfo-Panel gibt es ab Large, darunter führt der Info-Knopf zur Gruppenseite. Es gibt noch keinen Emoji-Knopf (Emojis lassen sich über die Systemtastatur eingeben), keine Suche und kein Kontextmenü auf Nachrichten, das gehört zu Phase 6 mit Reaktionen, Antworten und Bearbeiten. „Gelesen von“ zeigt Namen ohne Uhrzeit (siehe oben).

## Private Unterhaltungen

| Endpunkt | Zweck | Antwort |
|---|---|---|
| `POST /api/conversations/direct` mit `{ userId }` | Unterhaltung mit einer Person öffnen oder anlegen | 200 mit `conversationId`, 400 bei sich selbst, 404 sonst |

Regeln:

- **Nur über eine gemeinsame Gruppe.** Anlegen geht nur, wenn beide gerade eine aktive Gruppe teilen und keiner den anderen blockiert hat. Dieselbe Regel (`CanChatPrivatelyAsync`) entscheidet auch über das Weiterschreiben. Es gibt keine Kontaktanfragen.
- **Alle Fehlschläge sehen gleich aus.** Fehlende gemeinsame Gruppe, unbekannte Person, Blockade in einer der beiden Richtungen: immer dieselbe 404-Antwort mit demselben Text. So lässt sich weder prüfen, welche Nutzer es gibt, noch eine Blockade erkennen.
- **Vorhandene Unterhaltungen lassen sich immer öffnen.** Der Verlauf gehört beiden, auch wenn die Gruppe weggefallen ist oder jemand blockiert hat. Neue Nachrichten werden dann mit der neutralen Meldung abgelehnt, die Oberfläche zeigt „Du kannst hier nicht mehr schreiben“ ohne Grund.
- **Leere Unterhaltungen sieht nur, wer sie eröffnet hat.** `Conversations.InitiatorId` hält fest, wer geöffnet hat. Für die andere Person erscheint die Unterhaltung mit der ersten Nachricht (das `MessageCreated`-Ereignis lädt ihre Liste neu). So legt niemand durch bloßes Anklicken einen leeren Chat in die Liste eines anderen. Ohne Eröffner (`null`) ist sie für beide sichtbar.
- **Kontext.** Die Chat-Liste liefert `sharedGroupName` (bei mehreren gemeinsamen Gruppen die alphabetisch erste). Die Oberfläche zeigt „Gemeinsame Gruppe: …“ und im leeren Chat „Ihr kennt euch aus …“.
- **Einstieg.** In der Mitgliederliste einer Gruppe gibt es „Nachricht schreiben“ (nicht für sich selbst und nicht für Blockierte). Der Knopf öffnet oder legt die Unterhaltung an und springt hinein.
- **Status.** In privaten Chats gibt es keine Liste „Gelesen von“, nur die Haken (Gesendet, Zugestellt, Gelesen).

## Nachrichten melden

`POST /api/conversations/{id}/messages/{seq}/report` mit `{ reason, details }`. Antwort 204, 400 (eigene Nachricht, ungültiger Grund), 404, 409 (offene Meldung oder keine zuständige Moderation), 429.

- **Wohin die Meldung geht.** Gruppennachrichten an die Moderation der Gruppe. Private Nachrichten an die Moderation einer gemeinsamen aktiven Gruppe, bei mehreren der alphabetisch ersten (stabil und nachvollziehbar). Teilen die beiden keine Gruppe mehr, gibt es keine zuständige Moderation (409 mit dem Hinweis, die Person zu blockieren).
- **Private Nachrichten sind eine bewusste Weitergabe.** Der Dialog nennt vorher die Gruppe, deren Moderatoren die Nachricht sehen, und sagt, dass nur diese Nachricht geteilt wird, nicht der ganze Chat. In der Moderationsansicht steht „Aus einer privaten Unterhaltung. Die meldende Person hat nur diese Nachricht geteilt.“ Das ist ein Abwägen zwischen Schutz vor Belästigung in privaten Chats und Privatsphäre. Ein App-weites Team, das solche Fälle übernähme, gehört nicht zu dieser Phase.
- **Kopie des Textes.** `UserReports` speichert `MessageId`, `MessageText`, `MessageSentAt` und `MessageSource` zum Meldezeitpunkt. Spätere Änderungen (Phase 6: Bearbeiten und Löschen) ändern die Beweislage nicht.
- **Nur Sichtbares, nur Fremdes.** Eigene Nachrichten, Nachrichten vor dem Beitritt und unbekannte Nachrichten lassen sich nicht melden (Letztere beiden sehen für die meldende Person gleich aus: 404). Die gemeldete Person muss noch aktives Mitglied der zuständigen Gruppe sein.
- **Dieselben Regeln wie bei Personen.** Eine offene Meldung pro Melder, gemeldeter Person und Gruppe, auch für eine andere Nachricht derselben Person. Begrenzung pro Nutzer (`RateLimiting:Report…`). Die gemeldete Person erfährt weder Melder noch Text, Entscheidungen laufen wie in Schritt 6.
- **Oberfläche.** Neben fremden Nachrichten gibt es ein Menü (beim Hover oder Fokus sichtbar, auf Touch-Geräten immer) mit „Kopieren“ und „Nachricht melden“. Es ist per Tastatur bedienbar (Pfeiltasten, Esc gibt den Fokus zurück). In der Moderationsansicht erscheint der Auszug mit Zeit und Quelle.

## Ruhige Gruppen

- **Markierung.** Ein Hintergrundjob (`GroupActivityBackgroundService`) setzt Gruppen auf `Inactive`, wenn `LastActivityAt` länger als `Groups:InactiveAfterDays` (Standard 30) zurückliegt. Prüfung alle `Groups:CheckIntervalSeconds` (Standard 3600), abschaltbar mit `Groups:JobEnabled`. Archivierte Gruppen bleiben archiviert, die Prüfung ist wiederholbar.
- **Was zählt als Aktivität.** Nachrichten, Austritte und Entfernungen setzen `LastActivityAt`. Neu: Auch ein Beitritt durch den Matching-Lauf gilt als Lebenszeichen.
- **Wieder aktiv.** Eine Nachricht oder ein Beitritt macht die Gruppe wieder `Active`.
- **Nur eine Anzeige.** „Ruhig“ erscheint in „Meine Gruppen“, in der Chat-Liste und im Chat-Kopf. Das Matching füllt ruhige Gruppen weiter auf (nur archivierte nicht). Es wird nichts gelöscht oder aufgelöst.

