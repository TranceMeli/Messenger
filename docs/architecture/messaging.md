# Unterhaltungen und Nachrichten

Grundlage für den Chat (Phase 5). Stand: Datenmodell, Zugriffsprüfung, Senden, Verlauf, Chat-Liste, Lese- und Zustellstatus (REST). Echtzeit (SignalR), siehe [ADR-005](../decisions/ADR-005-phase-5-messaging.md).

## Tabellen

| Tabelle | Inhalt |
|---|---|
| `Conversations` | Typ `Group` oder `Direct`, bei Gruppen die `GroupId`, bei privaten Chats zwei sortierte Personen (`UserAId < UserBId`), `LastSeq`, `LastMessageAt` |
| `ConversationMembers` | Pro Nutzer `LastDeliveredSeq`, `LastReadSeq`, `LastReadSharedSeq` (was andere als gelesen sehen, siehe „Datenschutz-Einstellungen“), `IsMuted` (nur privat). Entsteht bei Bedarf und gibt kein Recht |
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
- **Kopie des Textes.** `UserReports` speichert `MessageId`, `MessageText`, `MessageSentAt` und `MessageSource` zum Meldezeitpunkt. Spätere Bearbeitungen und Löschungen ändern die Beweislage nicht. Eine bereits gelöschte Nachricht lässt sich nicht mehr melden (409), eine bearbeitete wird mit ihrem aktuellen Text gemeldet.
- **Nur Sichtbares, nur Fremdes.** Eigene Nachrichten, Nachrichten vor dem Beitritt und unbekannte Nachrichten lassen sich nicht melden (Letztere beiden sehen für die meldende Person gleich aus: 404). Die gemeldete Person muss noch aktives Mitglied der zuständigen Gruppe sein.
- **Dieselben Regeln wie bei Personen.** Eine offene Meldung pro Melder, gemeldeter Person und Gruppe, auch für eine andere Nachricht derselben Person. Begrenzung pro Nutzer (`RateLimiting:Report…`). Die gemeldete Person erfährt weder Melder noch Text, Entscheidungen laufen wie in Schritt 6.
- **Oberfläche.** Neben fremden Nachrichten gibt es ein Menü (beim Hover oder Fokus sichtbar, auf Touch-Geräten immer) mit „Kopieren“ und „Nachricht melden“. Es ist per Tastatur bedienbar (Pfeiltasten, Esc gibt den Fokus zurück). In der Moderationsansicht erscheint der Auszug mit Zeit und Quelle.

## Bearbeiten und Löschen

Phase 6, Schritt 1 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)).

- `PUT /api/conversations/{id}/messages/{seq}` mit `{ body }` ändert den Text einer eigenen Nachricht. Antwort 200 mit der Nachricht, 400 (leer oder zu lang), 403 (fremde Nachricht, auch für Moderatoren), 404, 409 (gelöscht oder Fenster geschlossen).
- `DELETE /api/conversations/{id}/messages/{seq}` löscht für alle. Antwort 204 (auch beim Wiederholen), 403, 404.
- **Bearbeitungsfenster.** 15 Minuten ab dem Senden (`Messaging:EditWindowMinutes`). Dieselbe Eingabe ohne Textänderung bekommt keinen Vermerk. Das Frontend blendet „Bearbeiten“ rechtzeitig aus (`EDIT_WINDOW_MINUTES`, muss zur Konfiguration passen), der Server entscheidet.
- **Löschen ist nicht begrenzt.** Der Absender darf jederzeit löschen, auch in einem schreibgeschützten privaten Chat (Lesezugriff genügt). Bearbeiten verlangt dagegen Schreibzugriff.
- **Der Text wird wirklich entfernt.** `Body` wird leer gesetzt, `DeletedAt` und `DeletedById` bleiben. Die Nummer bleibt, damit der Verlauf keine Lücke bekommt. Gemeldete Nachrichten behalten ihre Kopie in `UserReports`.
- **Moderation.** `DeleteMessages` für Moderatoren und Admins, nur im Gruppenchat und nur gegenüber niedrigeren Rollen. Nachrichten von Personen, die die Gruppe verlassen haben, kann die Moderation weiter löschen. `DeletedById` ist das Protokoll. Die Oberfläche sagt offen „von der Moderation gelöscht“.
- **Echtzeit.** `MessageEdited` (mit neuem Text) und `MessageDeleted` (ohne Text, mit `byModeration`) gehen an dieselbe Zielgruppe wie neue Nachrichten, nach dem Speichern. Wer den Zugriff verloren hat, bekommt sie nicht.
- **Verpasste Änderungen.** Das Nachladen nach Nummer (`afterSeq`) findet Änderungen an älteren Nachrichten nicht. Nach einem Wiederverbinden holt der Client darum die neuesten 50 Nachrichten noch einmal. Ältere Änderungen sieht er erst beim nächsten Laden. Die cursorbasierte Synchronisierung (Phase 9) löst das grundsätzlich.
- **Anzeige.** Platzhalter „Du hast diese Nachricht gelöscht“, „Diese Nachricht wurde gelöscht“ oder „… von der Moderation gelöscht“, Vermerk „bearbeitet“, Vorschau in der Chat-Liste ohne Text. Bearbeiten läuft im Eingabefeld mit Leiste „Nachricht bearbeiten“ (Enter speichert, Esc bricht ab), ein unfertiger Entwurf bleibt erhalten. Löschen fragt vorher nach.

## Antworten und Reaktionen

Phase 6, Schritt 2 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)).

**Antworten**

- `POST …/messages` nimmt optional `replyToMessageId`. Das Original muss in derselben Unterhaltung liegen und für den Absender sichtbar sein (sonst 404), und es darf nicht gelöscht sein (409).
- Die Nachricht liefert `replyTo`, ein Zitat mit Absender, Nummer und auf 140 Zeichen gekürztem, einzeiligem Text. Das Zitat verrät nie, was der Betrachter nicht sehen darf: Liegt das Original vor seinem Beitritt, steht dort nur `unavailable` ohne Namen und Text. Bei einem Absender, den der Betrachter blockiert hat, bleibt der Text leer, bei einem gelöschten Original ebenfalls (`isDeleted`).
- Das Ereignis `MessageCreated` trägt nur `replyToMessageId`. Weil das Zitat vom Betrachter abhängt, lädt der Client eine Antwort per REST nach, statt sie aus dem Ereignis zu bauen.
- Wird das Original bearbeitet oder gelöscht, aktualisiert der Client die Zitate im geladenen Verlauf sofort (neuer Text beziehungsweise Platzhalter).
- Ein Tipp auf das Zitat springt zum Original, lädt dafür bis zu zehn Seiten älteren Verlauf nach und hebt die Nachricht kurz hervor. Findet er sie nicht, sagt eine Meldung es.

**Reaktionen**

- Feste Auswahl: 👍 ❤️ 😂 😮 🙏 🎉 (`Reactions.Allowed`, im Frontend `REACTION_EMOJIS`). Eine Person kann jedes Emoji einmal pro Nachricht setzen, mehrere verschiedene sind möglich. Tabelle `MessageReactions` mit dem Schlüssel (Nachricht, Person, Emoji).
- `PUT …/messages/{seq}/reaction` mit `{ emoji, active }` setzt oder entfernt. Wiederholen ist wirkungslos. Antwort 200 mit den Zählern der Nachricht, 400 (Emoji nicht in der Auswahl), 403 (schreibgeschützter privater Chat), 404, 409 (Nachricht gelöscht). Reagieren verlangt Schreibzugriff, wie das Senden.
- `GET …/messages/{seq}/reactions` liefert „Wer hat reagiert?“ je Emoji mit Namen. Lesezugriff genügt.
- **Blockierte zählen nicht.** Reaktionen von Personen, die der Betrachter blockiert hat, fehlen in Zählern und Listen. Für alle anderen zählen sie weiter. Dasselbe Prinzip wie bei blockierten Nachrichten.
- **Gelöschte Nachrichten verlieren ihre Reaktionen**, und auf sie lässt sich nicht mehr reagieren.
- **Ereignis `ReactionsChanged`** (Unterhaltung, Nachricht, Nummer) geht an die Zielgruppe der Unterhaltung, nur wenn sich wirklich etwas geändert hat. Es nennt weder Person noch Emoji, denn Zähler und „von mir“ sind für jeden anders. Der Client lädt die eine Nachricht neu (gebündelt, 200 ms).
- **Anzeige.** Die Leiste mit den sechs Emojis steht oben im Nachrichtenmenü (per Tastatur erreichbar, „gesetzt“ mit Rand und `aria-checked`). Unter der Nachricht stehen Chips mit Zähler. Ein Tipp setzt oder entfernt die eigene Reaktion, sofort sichtbar und bei einer Ablehnung zurückgenommen. Screenreader hören Namen („Daumen hoch, 2, von dir“) statt Emoji-Zeichen. Im schreibgeschützten Chat sind Chips nur Anzeige, Leiste und „Antworten“ entfallen.

## Anhänge (Medien)

Phase 6, Schritt 3 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)).

**Schnittstellen**

- `POST /api/conversations/{id}/attachments` (Formular: `file`, `clientMessageId`, optional `caption`, `replyToMessageId`) sendet eine Nachricht mit einer Datei. 201 beim Speichern, 200 bei einer Wiederholung derselben `clientMessageId` (dann wird nichts ein zweites Mal gespeichert). 400 (Typ nicht erlaubt, zu groß, leer, beschädigt), 403 (schreibgeschützt), 404, 409, 413 (Anfrage über der Obergrenze), 429. Begrenzt wie das Senden (`messages`).
- `GET /api/conversations/{id}/messages/{seq}/attachment[?thumbnail=true]` liefert die Datei oder die Vorschau. Nur für Mitglieder mit Lesezugriff und nur ab ihrem Beitritt, sonst 404, ebenso für gelöschte Nachrichten.
- Eine Nachricht hat höchstens einen Anhang. Der Text ist die Beschriftung und darf fehlen. `MessageDto.attachment` nennt Dateiname, Typ, Art (`Image` oder `File`), Größe, bei Bildern Breite und Höhe.

**Prüfung (Server)**

- **Typ aus dem Inhalt, nie aus Endung oder Angabe des Absenders.** Erlaubt: JPEG, PNG, GIF, WebP, PDF, Textdateien (nur `.txt`, `.csv`) und Office-Dokumente (`.docx`, `.xlsx`, `.pptx`, geprüft an den Teilen des ZIP-Archivs). Alles andere ist verboten, auch SVG, HTML, Skripte und beliebige Archive. Ein Programm mit der Endung „.jpg“ bleibt ein Programm und wird abgelehnt.
- **Größe** höchstens 10 MB (`Media:MaxBytes`), gelesen mit Zähler statt blind. **Bildpunkte** höchstens 40 Mio. (`Media:MaxPixels`), geprüft am Dateikopf, bevor das Bild entpackt wird (Schutz vor Dekompressionsbomben).
- **Dateiname** bereinigt: ohne Pfad und Sonderzeichen, mit der Endung des erkannten Typs, höchstens 120 Zeichen. Der Speicherschlüssel enthält nichts vom Absender (`yyyy/MM/<32 Hex>`).
- **Bilder** werden neu kodiert. Dabei fallen Metadaten weg (Aufnahmeort, Gerät, Zeitpunkt), die Drehung aus den Metadaten wird angewendet. Animierte GIFs bleiben unverändert. Zu jedem Bild entsteht eine WebP-Vorschau (längste Seite 480 px, `Media:ThumbnailPixels`).

**Speicher**

- `IMediaStorage` (Speichern, Lesen, Löschen). Heute `FileSystemMediaStorage` im Ordner `Media:RootPath` (in Docker `/data/media` im Volume). Schlüssel werden streng gegen ein Muster geprüft, damit keiner aus dem Ordner hinausführt. Geschrieben wird erst in eine Nebendatei und dann umbenannt. Ein Wechsel zu S3 ist ein Austausch der Implementierung.
- Nachricht und Anhang entstehen gemeinsam. Scheitert das Speichern, werden die Dateien wieder gelöscht. **Löschen der Nachricht entfernt Dateien und Zeile** (nach dem erfolgreichen Speichern der Löschung).

**Auslieferung**

- Kein Link, den man weitergeben könnte: Die App lädt Dateien mit Anmeldung und zeigt sie über eine Adresse im Speicher (`lib/mediaCache.ts`, die jüngsten 60 bleiben im Speicher, beim Abmelden und beim Löschen wird freigegeben). Das war die Entscheidung gegen kurzlebige signierte Links.
- Jede Antwort trägt `X-Content-Type-Options: nosniff`, `Content-Security-Policy: default-src 'none'; sandbox` und `Cache-Control: private`. Bilder werden inline gezeigt, alles andere als Download (`Content-Disposition: attachment`). Text kommt als `text/plain`, nie als HTML.

**Oberfläche**

- Büroklammer im Eingabefeld mit „Foto wählen“ und „Datei wählen“ sowie den Grenzen als Hinweis. Eingefügte Bilder (Strg+V) werden wie gewählte behandelt. Der bisher getippte Text wird zur Beschriftung.
- Offensichtlich Falsches (zu groß, Endung nicht erlaubt) wird schon im Browser abgewiesen, ohne Upload. Es ist nur Komfort, der Server prüft den Inhalt immer selbst.
- Der Upload erscheint sofort als Nachricht mit Vorschau, Fortschrittsbalken (`role="progressbar"`) und „Abbrechen“. Bei einem Verbindungsfehler bleibt die Datei im Speicher und „Erneut senden“ sendet sie mit derselben ID. Wo eine Wiederholung nichts ändert (zu groß, Typ), bietet der Chat „Andere Datei wählen“.
- Bilder zeigen eine Vorschau mit reserviertem Platz (kein Springen beim Laden), ein Tipp öffnet die Vollbild-Ansicht mit dem Original, Name, Absender und Beschriftung (Esc schließt, Fokus bleibt im Dialog und kehrt zurück). Dokumente erscheinen als Zeile mit Name, Größe und Typ und einem Knopf zum Herunterladen.
- Chat-Liste und Zitate nennen Dateien ohne Text als „Foto“ beziehungsweise nach dem Dateinamen.

**Grenzen**

- Die Moderation sieht bei einer gemeldeten Nachricht mit Datei den Text und den Dateinamen (`[Anhang: Name]`), nicht die Datei. Löscht der Absender die Nachricht, ist die Datei weg.
- Kein Virenscan. Die Prüfung verhindert, dass etwas als Bild oder Dokument durchgeht, was keins ist, aber ein präpariertes PDF oder Office-Dokument bleibt eines. Dokumente werden deshalb heruntergeladen und nie im Browser ausgeführt. Ein Scanner gehört in den Betrieb (ADR-007).
- Ende-zu-Ende-Verschlüsselung (Phase 10) macht die serverseitige Bildverarbeitung unmöglich. Dann muss sie auf den Client wandern.

## Archiv, Anheften und Emoji

Phase 6, Schritt 4 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)).

**Archiv und Anheften sind persönlich.** Sie stehen an der eigenen Zeile in `ConversationMembers` (`IsArchived`, `PinnedAt`). Was ich archiviere oder anhefte, ändert die Liste der anderen nicht.

- `PUT /api/conversations/{id}/archive` mit `{ archived }` und `PUT …/pin` mit `{ pinned }`. Antwort 204, 404 (kein Zugriff, auch Ausgetretene), 409 (zu viele Anheftungen). Wiederholen ist wirkungslos. Lesezugriff genügt, auch schreibgeschützte Chats lassen sich archivieren und anheften.
- **Höchstens drei Anheftungen** (`ConversationMember.MaxPinned`). Gezählt werden nur Chats, die der Nutzer noch sieht: Eine angeheftete Gruppe, die er verlassen hat, belegt keinen Platz. Die ältere Anheftung steht oben.
- **Archivieren löst eine Anheftung, Anheften holt aus dem Archiv.** Beides zugleich wäre widersprüchlich.
- **Neue Nachrichten holen einen Chat aus dem Archiv zurück**, serverseitig beim Speichern (Text und Datei): für den Absender selbst und für alle, die den Chat nicht stummgeschaltet haben und den Absender nicht blockiert haben. Stumme Chats bleiben im Archiv, das ist ihr Zweck. Der Client nimmt das vorweg, damit nichts flackert.
- **Badge.** Archivierte und stumme Chats zählen nicht für `TotalUnread` und den Zähler im Reiter.
- **Echtzeit.** `ConversationChanged` mit dem Grund `ListChanged` geht an die betroffenen Nutzer, also an die anderen Geräte der Person, die archiviert oder angeheftet hat, und an alle, deren Chat zurückgekehrt ist. Die Clients laden dann die Liste neu.
- **Chat-Liste.** Oben „Angeheftet“, darunter „Alle Chats“ (die Überschrift erscheint nur, wenn etwas angeheftet ist, sonst nur für Screenreader). Unten ein Eintrag „Archiviert n“ öffnet die Archivansicht mit dem Hinweis „Archivierte Chats kommen zurück, sobald eine neue Nachricht eintrifft. Stummgeschaltete bleiben im Archiv.“ Filter gelten für Angeheftete mit, der Archiv-Eintrag erscheint nur ohne Filter.
- **Menü.** Rechtsklick oder der Knopf rechts in der Zeile (bei Hover und Fokus) öffnen: Anheften, Stummschalten, Archivieren, „Als gelesen markieren“ (nur mit Ungelesenem). Dasselbe Menü sitzt im Kopf des geöffneten Chats, das ist der Weg auf Touch-Geräten (ein Knopf in der Zeile würde dort Zeit und Zähler verdecken). Bei drei Anheftungen ist „Anheften“ ausgegraut und sagt warum. Der Server prüft die Grenze immer.
- **Rückmeldung.** Archivieren zeigt „Chat archiviert“ mit „Rückgängig“, alles andere eine kurze Meldung (`role="status"`). Die Meldung liegt im Store, nicht an der Zeile, weil die Zeile beim Archivieren sofort aus der Liste verschwindet.

**Emoji-Knopf.** Neben der Büroklammer öffnet er eine Auswahl mit vier Kategorien und rund 70 Zeichen, jedes mit deutschem Namen. Ein Tipp fügt das Zeichen am Cursor ein (eine Auswahl wird ersetzt), die Auswahl bleibt für weitere offen, Esc schließt und gibt den Fokus ans Textfeld zurück. Pfeiltasten bewegen sich im Raster. Bewusst ohne Zusatzpaket und ohne Suche. Alles andere geht über die Emoji-Tastatur des Systems.

## Suche

Phase 6, Schritt 5 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)). Die Suche läuft auf dem Server, weil der Client nur einen Teil des Verlaufs kennt.

**Index.** `MessageSearch` ist eine PostgreSQL-Tabelle mit einer Zeile je nicht gelöschter Nachricht: `MessageId` (Fremdschlüssel mit `ON DELETE CASCADE`), `ConversationId` und `Document`, ein `tsvector` aus Text und Dateiname (der Name einer angehängten Datei zählt zur Suche) mit GIN-Index. Die Textsuch-Konfiguration `weeoo` (Kopie von `simple` mit dem Wörterbuch `unaccent`) macht Groß-/Kleinschreibung und Akzente egal („cafe“ findet „Café“), in Index, Anfrage und Auszug gleichermaßen. Sie **stemmt bewusst nicht**: Mit Wortanfängen als Suchbegriff verhält sich Stemming unvorhersehbar. Der Index ist reines SQL (Migration `MessageSearch`), nicht Teil des EF-Modells.

- **Trigger halten ihn aktuell.** Neue Nachricht: Zeile dazu. Bearbeiten oder Löschen: alte Zeile weg, bei einer nicht gelöschten Nachricht eine neue. Datei angehängt: Dateiname in die Zeile. **Gelöschte Nachrichten haben keine Zeile**, ihr Text (leer) und ihr Dateiname sind aus dem Index verschwunden. Die Migration baut den Index aus dem Bestand.
- **Der Index kennt keine Rechte.** Wer was sehen darf, entscheidet `SearchService` bei jeder Anfrage selbst.

**Endpunkt.** `GET /api/search?q=…&type=all|groups|direct&limit=30` (höchstens 50). Antwort: `chats` (Namen von Gruppen und Personen, höchstens 10), `messages` (mit Auszug in Stücken `{ text, match }`, Dateiname, Absender, Chat, `seq`, `isArchived`) und `hasMore`. Pro Nutzer begrenzt (Richtlinie „search“, Standard 60 pro 60 Sekunden).

**Eingabe.** Der Begriff wird nie roh an den Index gegeben. Er wird in Wörter aus Buchstaben und Ziffern zerlegt, Wörter unter zwei Zeichen fallen weg, es zählen höchstens acht. Jedes Wort bekommt `:*` (Wortanfang) und die Wörter werden mit `&` verbunden, alle müssen vorkommen. Weil nur Buchstaben und Ziffern durchkommen, sind Anführungszeichen, Klammern, `|`, `!` und Doppelpunkte Text und nie ein Befehl der Abfragesprache (`to_tsquery`). Ohne verwertbares Wort, über 100 Zeichen, unbekannter Filter oder falsches Limit gibt es 400.

**Wer was findet.** Nur Unterhaltungen, die der Nutzer noch sieht (aktives Mitglied oder Teilnehmer eines privaten Chats). Dazu:

- Nachrichten **ab seinem Beitritt** (`GroupMember.JoinedAt`), nicht davor.
- **Keine gelöschten** Nachrichten und **keine von Personen, die er blockiert hat**.
- **Archivierte Chats werden mitdurchsucht** und im Treffer als „Archiviert“ gezeigt.
- Wer eine Gruppe verlassen hat, findet ihre Nachrichten nicht mehr.

Der Index liefert höchstens 200 Kandidaten, geordnet nach `ts_rank` und dann nach Datum (neuere zuerst). Der Auszug kommt von `ts_headline` und markiert Treffer mit Steuerzeichen, die der Dienst in Stücke `{ text, match }` übersetzt. Erst danach werden Sichtbarkeit und Blockaden gefiltert, deshalb ist `hasMore` auch dann gesetzt, wenn die Kandidaten voll waren. Wer sehr viele Treffer hat, bekommt den Hinweis auf einen genaueren Begriff.

**Oberfläche.** Das Suchfeld sitzt über den Filtern der Chat-Liste, Strg+K (Mac: Cmd+K) springt hinein. Die Filter „Gruppen“ und „Privat“ gelten auch für die Suche. Bei leerem Feld erscheint der Verlauf der letzten sechs Begriffe, **nur im `sessionStorage`** dieses Tabs und beim Abmelden gelöscht, einzeln entfernbar. Eingaben werden 300 ms gebündelt, eine ältere Antwort überschreibt nie eine neuere, und eine laufende Anfrage wird abgebrochen. Treffer werden als Stücke mit `<mark>` gezeigt, nie als HTML (Nachrichtentext wird nie als Markup eingesetzt).

**Sprung zur Nachricht.** Ein Treffer führt nach `/chat/{id}?m={seq}`. `ChatPane` lädt dann den Verlauf nach (bis zu 40 Seiten à 50 Nachrichten) und scrollt zur Nachricht, die kurz hervorgehoben wird. Liegt sie weiter zurück oder ist inzwischen gelöscht, steht dort „Die Nachricht ist nicht mehr verfügbar.“

**Grenzen.** Es gibt keine Suche nach Personen außerhalb der eigenen Chats, keine Filter nach Datum oder Person und keine Suche im Text einer Antwort-Vorschau. Mit der Ende-zu-Ende-Verschlüsselung (Phase 10) muss die Suche auf den Client wandern, der Server sieht dann keinen Text mehr.

## Datenschutz-Einstellungen

Phase 6, Schritt 6 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)). Die Einstellungen liegen in `UserSettings` (eine Zeile je Nutzer, entsteht bei Bedarf, ohne Zeile gilt alles „an“) und werden **immer vom Server durchgesetzt**. Die Oberfläche spart sich nur unnötige Anfragen.

- `GET /api/settings` und `PUT /api/settings` mit `{ sendReadReceipts, sendTyping }`. Jeder sieht und ändert nur die eigenen, und sie werden nie an andere ausgeliefert.

**Lesebestätigungen** wirken **in beide Richtungen**:

- Wer sie abschaltet, bewegt weiter seinen eigenen Lesezeiger (`LastReadSeq`, daraus kommt sein Ungelesen-Zähler), aber nicht den **geteilten** Zeiger `LastReadSharedSeq`. Andere sehen nur den geteilten. So bleiben bereits gesendete Bestätigungen bestehen, und neue entstehen nicht.
- Wer sie abgeschaltet hat, sieht bei den eigenen Nachrichten nie „Gelesen“ und kein „Gelesen von n“, nur „Zugestellt“. Die Berechnung (`ReceiptCalculator.RecipientsAsync`) setzt dafür den Lesestand aller Empfänger auf 0, `GET …/receipts` liefert dann eine leere Liste „Gelesen von“.
- In Gruppen heißt „Gelesen“, dass **alle** gelesen haben. Eine Person ohne Bestätigungen hält die Nachricht damit bei „Zugestellt“, die anderen zählen weiter in „Gelesen von n“.
- Beim Einschalten wird nichts nachgeholt. Der geteilte Zeiger springt erst beim nächsten Lesen vor. **Ehrliche Grenze:** Er ist ein Zeiger und keine Liste, deshalb gelten dann auch Nachrichten als gelesen, die zwischen dem Ausschalten und dem nächsten Lesen gelesen wurden und davor liegen.
- Beim Abschalten oder Einschalten laden die geöffneten Verläufe den Stand ihrer eigenen Nachrichten neu (`refreshAllStatuses`), damit schon angezeigte Haken stimmen.

**Tippanzeige**, ebenfalls in beide Richtungen: Wer sie abgeschaltet hat, sendet keine (`Typing` liefert `false`) und bekommt keine fremden Ereignisse.

**Zuletzt online** gibt es nur für Mitglieder, die es im Profil freigegeben haben (`showLastSeen`), in der Mitgliederliste einer Gruppe (`GroupMemberDto.LastSeenDay`) und **nur auf den Tag genau** (Mitternacht UTC, angezeigt als „heute online“, „zuletzt gestern online“, „zuletzt vor n Tagen online“, ab einer Woche „vor über einer Woche“). Es gibt keinen Echtzeit-Punkt. Als Lebenszeichen dient `Device.LastSeenAt`, das bei der Anmeldung und bei jeder Erneuerung der Sitzung gesetzt wird, also etwa alle 15 Minuten, solange die App offen ist. Die eigene Zeile zeigt es nie.

**Einstellungsseite** unter `/settings` (Navigation „Einstellungen“): Benachrichtigungen (Push folgt mit Schritt 7, „Stumme Chats“ mit „Laut schalten“), Datenschutz (die zwei Schalter, die Erklärung bei abgeschalteten Lesebestätigungen, Links zu „Zuletzt online“ im Profil und „Blockierte Personen“ unter Geräte), Darstellung (System, Hell, Dunkel) und Konto. Jeder Schalter speichert sofort und springt bei einem Fehler zurück.

## Push-Mitteilungen (Web Push)

Phase 6, Schritt 7 ([ADR-007](../decisions/ADR-007-phase-6-chat-funktionen.md)). Nur Web. FCM und APNs gehören zu Desktop und Mobile und sind zurückgestellt.

**Einrichten.** Der Server braucht ein VAPID-Schlüsselpaar. `npm run push:keys` erzeugt es und legt es als Benutzergeheimnis der API ab (`Push:PublicKey`, `Push:PrivateKey`). **Der private Schlüssel wird nie angezeigt und liegt nie im Repository.** Ohne Schlüssel ist Push aus, `GET /api/push/config` meldet `enabled: false`, und die Einstellungsseite zeigt „Hier nicht verfügbar“. Weitere Werte: `Push:Subject` (Kontakt für die Push-Dienste, Vorgabe `https://localhost`, im Betrieb eine echte Adresse), `Push:TimeToLiveSeconds` (Vorgabe 3600), `Push:AllowedHosts`.

**Abonnement.** Tabelle `PushSubscriptions` (Adresse, Schlüssel, Nutzer, Gerät). Ein Gerät hat höchstens eines, die Adresse ist eindeutig.
- `PUT /api/push/subscription` legt das Abonnement des aktuellen Geräts an oder ersetzt es (`{ endpoint, keys: { p256dh, auth } }`, wie `PushSubscription.toJSON()` es liefert). Gleiche Anfragen ändern nichts. Meldet sich ein anderer Nutzer im selben Browser an, geht die Adresse auf ihn über.
- `POST /api/push/subscription/remove` löscht es (POST, weil die Adresse ein Geheimnis ist und nicht in eine URL gehört). `POST /api/push/test` schickt eine Testmitteilung an das aktuelle Gerät.
- **Die Adresse wird geprüft:** nur https, ohne Zugangsdaten, nur bei bekannten Push-Diensten (`fcm.googleapis.com`, `push.services.mozilla.com`, `push.apple.com`, `notify.windows.com`, jeweils samt Unterdomänen). Der Server ruft die Adresse später selbst auf, sie darf deshalb nie auf beliebige Server zeigen.
- **Ein abgemeldetes oder widerrufenes Gerät verliert sein Abonnement** sofort (Abmelden, „Gerät abmelden“, „Alle anderen abmelden“). Ein Abonnement, das der Push-Dienst als abgelaufen meldet (404 oder 410), löscht sich beim nächsten Versuch selbst.

**Zustellung.** `ChatEvents.MessageCreatedAsync` stellt einen Auftrag in `PushQueue`. Ein Hintergrunddienst (`PushDeliveryService`) stellt ihn zu, damit das Senden nie darauf wartet und nie daran scheitert. Wer eine Mitteilung bekommt, bestimmt die Datenbank im Moment der Zustellung: aktive Mitglieder (bei privaten Chats die andere Person), **ohne den Absender, ohne Stummgeschaltete und ohne Personen, die den Absender blockiert haben**. Nur neue Nachrichten lösen aus, nicht Bearbeiten, Löschen oder Reaktionen. Die Warteschlange ist auf 1000 Aufträge begrenzt (bei Überlauf fällt der älteste weg), ein Neustart verliert wartende Aufträge, denn nachgeholt wird nichts: Die Chat-Liste zeigt es ohnehin.

**Inhalt: nie der Nachrichtentext.** Die Mitteilung enthält nur Art (`message` oder `test`), Titel („Neue Nachricht in {Gruppe}“ oder „Neue Nachricht von {Name}“), die Unterhaltung und das Ziel des Klicks. Den Satz darunter („Tippe, um sie zu lesen.“) setzt der Service Worker selbst. Der Inhalt ist zusätzlich für den Browser verschlüsselt.

**Sprache.** Die Push-Nachricht trägt `lang` (`de` oder `en`), genommen aus dem Profil der Empfängerin oder des Empfängers (`UserProfile.Language`, vom Client beim Wechsel der Sprache gesetzt, ADR-009). Der Service Worker wählt danach den Satz („Tippe, um sie zu lesen.“ / „Tap to read it.“). Die Testmitteilung folgt der Sprache der Anfrage (`Accept-Language`). Der Titel („Neue Nachricht in {Gruppe}“ / „New message in {Gruppe}“, bei privaten Chats „von {Name}“ / „from {Name}“) entsteht ebenfalls in dieser Sprache. Gruppen- und Personennamen bleiben, wie sie sind.

**Service Worker** (`apps/web/public/sw.js`). Er zeigt die Mitteilung, **außer WeeOo ist offen und sichtbar**: Dann zeigt der Chat die Nachricht schon in Echtzeit. Eine Mitteilung je Chat (`tag`), weitere ersetzen sie. Ein Klick bringt das offene Fenster zur Unterhaltung, ohne Neuladen (`postMessage` an die App, die zum Pfad wechselt), oder öffnet ein neues.

**Einstellungsseite.** Eine Zeile „Push-Benachrichtigungen“ mit den vier Zuständen des Mockups: **eingeschaltet** (Schalter an, dazu „Testmitteilung senden“), **ausgeschaltet** (Schalter aus), **im Browser blockiert** (nur der Nutzer kann das in den Website-Einstellungen ändern) und **hier nicht verfügbar** (Browser ohne Push oder Server ohne Schlüssel, mit dem jeweiligen Grund). Einschalten fragt den Browser um Erlaubnis (nur aus dem Klick heraus möglich), abonniert mit dem öffentlichen Schlüssel des Servers und meldet das Abonnement an. Scheitert das, nimmt es das Abonnement im Browser zurück. Beim Start der Chat-Verbindung gleicht die App ein vorhandenes Abonnement still für den angemeldeten Nutzer ab (`syncPushSubscription`, fragt nie nach einer Erlaubnis).

**Grenzen, ehrlich:**
- Ein Test mit einem echten Browser und echtem Push-Dienst ist nicht automatisiert möglich (ein Test-Browser kann Mitteilungen weder erlauben noch abonnieren). Geprüft sind der Versand gegen einen lokalen Push-Dienst (VAPID, Verschlüsselung, Antwortcodes), die Zustellungsregeln und die Oberfläche je Zustand. **Ob eine Mitteilung auf dem Bildschirm erscheint, ist von Hand zu prüfen.**
- Die Bibliothek `WebPush` sendet das ältere Format (VAPID-Entwurf, `aesgcm`). Chrome, Edge und Firefox verstehen es. **Safari (und iOS) erwartet die neuen RFCs 8291/8292 und ist ungeprüft.**
- Mitteilungen brauchen auf anderen Geräten als `localhost` eine https-Adresse.
- Mit der Ende-zu-Ende-Verschlüsselung (Phase 10) bleibt der Inhalt unproblematisch, denn er enthält nie Text.

## Ruhige Gruppen

- **Markierung.** Ein Hintergrundjob (`GroupActivityBackgroundService`) setzt Gruppen auf `Inactive`, wenn `LastActivityAt` länger als `Groups:InactiveAfterDays` (Standard 30) zurückliegt. Prüfung alle `Groups:CheckIntervalSeconds` (Standard 3600), abschaltbar mit `Groups:JobEnabled`. Archivierte Gruppen bleiben archiviert, die Prüfung ist wiederholbar.
- **Was zählt als Aktivität.** Nachrichten, Austritte und Entfernungen setzen `LastActivityAt`. Neu: Auch ein Beitritt durch den Matching-Lauf gilt als Lebenszeichen.
- **Wieder aktiv.** Eine Nachricht oder ein Beitritt macht die Gruppe wieder `Active`.
- **Nur eine Anzeige.** „Ruhig“ erscheint in „Meine Gruppen“, in der Chat-Liste und im Chat-Kopf. Das Matching füllt ruhige Gruppen weiter auf (nur archivierte nicht). Es wird nichts gelöscht oder aufgelöst.

