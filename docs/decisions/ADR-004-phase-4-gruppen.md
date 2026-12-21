# ADR-004: Phase 4, Gruppen, Entscheidungen und Plan

Status: Phase 4 abgeschlossen (2026-11-26). Alle Schritte 1 bis 7 sind umgesetzt und getestet

## Entscheidungen

| Thema | Entscheidung |
|---|---|
| Admin verlässt die Gruppe | Es rückt ein vorhandener Moderator auf (dienstältester). Gibt es keinen, wird das dienstälteste Mitglied Admin. |
| Gruppe unter 3 aktiven Mitgliedern | Sie bleibt bestehen und wird als „sucht Mitglieder“ markiert. Der Matching-Lauf füllt solche Gruppen zuerst auf. Es wird nichts gelöscht oder aufgelöst (Prompt 2.4). |
| Gruppe ohne aktive Mitglieder | Status `Archived`. Die Daten bleiben erhalten. |
| Gemeldete Nutzer | Sehen nur die Entscheidung (z. B. Verwarnung, Entfernung), weder die meldende Person noch den Wortlaut der Meldung. |
| Wer Meldungen sieht | Nur Moderatoren und Admins der betroffenen Gruppe. Kein App-weites Team in dieser Phase. |
| Inaktivität von Gruppen | Wird erst mit dem Chat (Phase 5) umgesetzt. Vorher gäbe es kein Signal für „ruhig“. |
| Austritt | Endgültig für diese Gruppe: Sie wird dem Nutzer nie wieder automatisch zugeordnet. Rückgängig gibt es nur beim Stummschalten. |

## Plan

Jeder Schritt endet mit Tests und einer Freigabe, bevor der nächste beginnt.

### Schritt 0: Mockups für die neuen Oberflächen
Gruppendetail mit Mitgliederliste, Melden-Dialog, Blockieren, Moderationsansicht für Meldungen, Hinweis nach einer Maßnahme, Seite „Blockierte Personen“. „Gruppe verlassen“ und „Stummschalten mit Rückgängig“ gibt es schon.

### Schritt 1: Rechte und Rollen zentral
- Eine Berechtigungsmatrix in der Domain (`GroupPermissions`): wer darf Gruppeninfos ändern, Rollen vergeben, Mitglieder entfernen, Meldungen sehen.
- Ein einziger serverseitiger Prüfer (`IGroupAuthorizer`) für alle Endpunkte. Keine Rechteprüfung in Controllern oder im Frontend allein.
- Nicht-Mitglieder sehen Gruppen nicht und bekommen 404 statt 403, damit keine Existenz verraten wird.

### Schritt 2: Verlassen und Stummschalten
- `POST /api/groups/{id}/leave`: Status `Left`, Austrittsdatum, Historie `Left`. Admin-Nachfolge wie oben. Letztes Mitglied: Gruppe `Archived`.
- `PUT /api/groups/{id}/mute`: Schalter, Rückgängig im Frontend.
- Oberfläche: Bestätigung mit Folgen, „Rückgängig“ beim Stummschalten.
- Umgesetzt (2026-11-26). Wichtig für Folgearbeit:
  - Austritt und Matching-Lauf teilen sich eine Sperre (`MatchingGate`). So bekommt eine Gruppe, die gerade ihr letztes Mitglied verliert, keinen Neuzugang mehr. Die Sperre gilt pro Prozess; bei mehreren API-Instanzen braucht es eine verteilte Sperre (ADR-003).
  - Zweimal verlassen ist kein Fehler im System: Der zweite Aufruf bekommt 404, weil die Mitgliedschaft schon beendet ist. Stummschalten ist idempotent (immer 204).
  - Die Dialog- und Hinweis-Bausteine (`WDialog`, `WToast`) sind in `packages/ui` und für Melden/Blockieren (Schritt 5) wiederverwendbar.

### Schritt 3: Zusammensetzung nach Austritten
- Der Matching-Lauf erkennt Gruppen mit weniger als 3 aktiven Mitgliedern und füllt sie vor allen anderen auf.
- Die Gruppenbewertung der Engine zeigt, ob eine Gruppe noch zusammenpasst. Anzeige „sucht Mitglieder“ in „Meine Gruppen“.
- Umgesetzt (2026-11-26):
  - Schwelle ist `Matching:MinActiveMembers` (Standard 3). Die Engine kennt sie über `IsUnderstaffed`.
  - Im Lauf probiert jeder Wartende zuerst nur die zu kleinen Gruppen. Passt er dort über der Mindestschwelle (`MinAssignmentScore`), kommt er dorthin, auch wenn eine volle Gruppe besser passen würde. Sonst gilt die normale Rangliste.
  - Wer eine Gruppe verlassen hat, wird ihr auch dann nicht zugeordnet, wenn sie Mitglieder sucht.
  - `GET /api/groups/mine` liefert `seeksMembers`, die Karte zeigt „Sucht Mitglieder“ als Text-Abzeichen.
  - Offen: Die Anzeige der Engine-Bewertung, ob die Gruppe noch zusammenpasst, kommt mit der Gruppendetailseite (Schritt 4).

### Schritt 4: Gruppendetail und Verwaltung
- `GET /api/groups/{id}` mit Mitgliedern. Sichtbar sind nur die Angaben, die jedes Mitglied freigegeben hat (Profil-Sichtbarkeit).
- Admin: Name und Beschreibung ändern, Rollen vergeben (Moderator ernennen oder entziehen).
- Oberfläche: Gruppendetailseite.
- Umgesetzt (2026-11-26):
  - `GET /api/groups/{id}` (Mitglied: ViewGroup, sonst 404), `PUT /api/groups/{id}` (Name, Beschreibung, nur Admin) und `PUT /api/groups/{id}/members/{userId}/role` (nur Admin, nur „Member“ oder „Moderator“).
  - Mitglieder sehen von anderen nur freigegebene Angaben: Bio nur bei `ShowBio`, Sprache und Zeitzone nur bei `ShowLanguageAndTimeZone`. E-Mail-Adressen werden nie ausgeliefert. „Zuletzt online“ gibt es noch nicht (kein Signal vor dem Chat).
  - Admins ändern ihre eigene Rolle nicht und ernennen keinen zweiten Admin. Admin wechselt nur durch die Nachfolge beim Austritt. Die Rollenvergabe nutzt dieselbe Sperre wie Austritt und Matching.
  - Die Detailseite (`/groups/:id`) blendet Verwaltung nach den Rechten ein, die der Server mitliefert. Maßgeblich bleibt die Prüfung im Server.
  - Gruppennamen sind nicht eindeutig. Das ist gewollt, weil der Matching-Lauf Namen nur als Vorschlag vergibt.

### Schritt 5: Blockieren und Melden
- Neue Tabellen `UserBlock` und `UserReport` (Grund als Kategorie plus optionaler Text, Status offen/geprüft/abgeschlossen).
- Blockieren: Das Matching ordnet blockierte Paare nie derselben Gruppe zu. Die Engine bekommt die Blockliste als Eingabe.
- Melden: Mitglied meldet ein anderes Mitglied einer Gruppe. Schutz gegen Spam durch Rate Limiting und eine Meldung pro Fall.
- Oberfläche: Melden-Dialog, „Blockierte Personen“ in „Geräte und Sicherheit“.
- Umgesetzt (2026-11-26), Einzelheiten in [blocking-and-reporting.md](../architecture/blocking-and-reporting.md):
  - Blockieren nur gegen Personen aus einer gemeinsamen Gruppe (kein Abfragen, wer existiert). Die Engine trennt blockierte Paare in beide Richtungen, beim Einsortieren und beim Bilden neuer Gruppen.
  - Melden mit Kategorie und freiem Text, eine offene Meldung pro Fall, Begrenzung pro Nutzer.
  - Oberfläche: Melden und Blockieren auf der Gruppendetailseite, „Blockierte Personen“ unter „Geräte“.
  - Bewusst nicht Teil dieses Schritts: Wer die Meldungen sieht und entscheidet (Schritt 6). Bis dahin liegen sie offen in der Datenbank.

### Schritt 6: Moderation
- Neue Tabelle `ModerationAction` (Verwarnung, Entfernung, Meldung abgewiesen), verknüpft mit der Meldung.
- Moderatoren und Admins sehen offene Meldungen ihrer Gruppen und entscheiden. Entfernte Mitglieder bekommen den Status `Removed` und die Gruppe wird ihnen nie wieder zugeordnet.
- Der betroffene Nutzer sieht die Entscheidung als Hinweis, ohne Meldenden und ohne Meldungstext.
- Jede Maßnahme wird protokolliert.
- Umgesetzt (2026-11-26), Einzelheiten in [blocking-and-reporting.md](../architecture/blocking-and-reporting.md):
  - Moderatoren und Admins sehen die Meldungen ihrer Gruppe und verwarnen, entfernen oder weisen ab. Rang und Befangenheit werden serverseitig geprüft.
  - Entfernte Personen verlieren den Zugang und bekommen die Gruppe nie wieder zugeordnet. Verwarnung und Entfernung erscheinen als Hinweis ohne Melder, Text und interne Notiz.
  - Jede Entscheidung steht in `ModerationActions` und im Log.
  - Bekannte Grenze: Meldungen gegen einen Admin kann ein Moderator nur abweisen. Dafür gibt es seit [ADR-010](ADR-010-konten-ohne-mailserver-und-app-moderation.md) das App-weite Moderationsteam.

### Schritt 7: Abschluss
Browser-Tests für den gesamten Ablauf (Austritt, Melden, Entscheidung, Hinweis), Dokumentation und UML.
- Umgesetzt (2026-11-26): `00-phase4-ablauf.spec.ts` läuft den ganzen Weg mit fünf Sitzungen (Rolle vergeben, melden, entscheiden, Hinweis, Admin geht, Nachfolge, keine erneute Zuordnung). UML-Abschnitte 13 bis 16 in [uml-diagramme.md](../architecture/uml-diagramme.md).
- Die Browser-Tests teilen sich eine Datenbank. Wer Gruppen im Matching-Pool hinterlässt, stört andere Tests. Deshalb nutzen sie eigene Interessen oder räumen mit `retireUser` auf (`helpers.ts`).

## Nicht Teil dieser Phase
Chat und Nachrichten (Phase 5), Inaktivitätsmarkierung, App-weites Moderationsteam, Benachrichtigungen per Push.

## Offene Punkte aus Phase 3, die mitlaufen
- Erledigt in [ADR-006](ADR-006-phase-3-nachtrag.md): Seite „Matching“ zum Ändern der Einstellungen nach dem Onboarding und Interessen vorschlagen (Freigabe automatisch ab drei Vorschlagenden).
