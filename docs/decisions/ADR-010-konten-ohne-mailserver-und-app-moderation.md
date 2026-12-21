# ADR-010: Konten ohne Mailserver und App-Moderation

Status: Beschlossen und umgesetzt am 2026-12-14

## Entscheidung

WeeOo läuft vorerst nur lokal, und es gibt keinen Mailserver. Trotzdem gibt es jetzt **E-Mail-Bestätigung**, **Passwort
vergessen und zurücksetzen** und ein **Moderationsteam für die ganze App**. Mails werden nicht verschickt, sondern in ein
lokales Postfach gelegt, das sich in der Entwicklung im Browser lesen lässt.

| Frage | Entscheidung |
|---|---|
| Wie werden Mails „verschickt“? | Schnittstelle `IEmailSender`. Die einzige Fassung, `LocalEmailSender`, speichert jede Mail in der Tabelle `LocalMails`. Ein echter SMTP-Dienst ersetzt sie später, ohne dass sich Aufrufer ändern. |
| Wo liest man sie? | Seite `/dev/mailbox` und Endpunkt `GET /api/dev/mailbox?to=…` (dazu `DELETE`). Offen und ohne Anmeldung, denn wer eine Bestätigung braucht, kann noch nicht angemeldet sein. |
| Wie wird sie geschützt? | Nur wenn `Account:LocalMailboxEnabled` gesetzt ist (in `appsettings.Development.json`), und nie in der Umgebung `Production`. Sonst antwortet der Endpunkt mit 404 und die Seite sagt, das Postfach sei aus. Wer es erreicht, könnte jedes Konto übernehmen, darum gehört es in keine echte Umgebung. |
| Muss die Adresse bestätigt sein? | Ja, `Account:RequireEmailConfirmation` (Vorgabe `true`). Die Registrierung antwortet dann mit **202** und gibt **keine Sitzung** aus. Erst nach dem Klick auf den Link ist die Anmeldung möglich. Ist die Pflicht aus, gilt die Adresse sofort als bestätigt, und die Registrierung antwortet wie bisher mit 200 und Sitzung. |
| Anmeldung vor der Bestätigung | 403 mit Code `EmailNotConfirmed`, **erst nach dem richtigen Passwort**. Wer das Passwort nicht kennt, erfährt nicht, ob die Adresse unbestätigt ist. Die Oberfläche bietet „Bestätigungsmail erneut senden“ an. |
| Gültigkeit der Links | Bestätigung 24 Stunden (`ConfirmationTokenHours`), Zurücksetzen 60 Minuten (`ResetTokenMinutes`). Jeder Link gilt **nur einmal**. Die Bestätigung erneuert den Sicherheitsstempel, das Zurücksetzen ändert ihn ohnehin. |
| Passwort vergessen | `POST /api/auth/forgot-password` antwortet **immer 204**, auch bei unbekannter Adresse, und ist ratenbegrenzt wie die übrigen Anmelde-Endpunkte. Mails gibt es nur für bekannte Adressen. |
| Passwort zurücksetzen | `POST /api/auth/reset-password`: neues Passwort mit den gewohnten Regeln. Danach sind **alle Sitzungen beendet**, eine Sperre nach Fehlversuchen endet, und die Adresse gilt als bestätigt (wer den Link aus der Mail benutzt, besitzt sie). Ein zu schwaches Passwort verbraucht den Link nicht. |
| Fehlermeldung bei Links | Ein einziger Text („Der Link ist ungültig oder abgelaufen“) für falsche, abgelaufene, benutzte und fremde Links, damit sich nichts erraten lässt. |
| Sprache der Mails | Aus `Accept-Language` der Anfrage (Deutsch oder English, siehe ADR-009). |
| Bestehende Konten | Die Migration setzt `EmailConfirmed` für alle vorhandenen Konten auf wahr. Sie stammen aus der Zeit vor der Pflicht und könnten sich sonst nicht mehr anmelden. Testkonten aus dem Seed sind bestätigt. |

### Moderationsteam der App

| Frage | Entscheidung |
|---|---|
| Was ist das? | Eine Rolle für die ganze App, unabhängig von Gruppen (`ApplicationUser.IsAppModerator`). Sie schließt die Lücke aus Phase 4: Meldungen gegen Admins konnte niemand entscheiden. |
| Wie wird man Mitglied? | Nur über die Konfiguration: `Account:AppModeratorEmails` (Liste von Adressen). Wer sich mit einer dieser **bestätigten** Adressen anmeldet, bekommt die Rolle. Es gibt keine Oberfläche dafür, und kein Nutzer kann sie sich selbst geben. In der Entwicklung ist `moderator@weeoo.test` eingetragen und als Testkonto angelegt. |
| Was sieht das Team? | Seite `/moderation` („Moderation“ in der Navigation) und `GET /api/moderation/app-reports`: Meldungen gegen **aktive Admins** von Gruppen, offene zuerst, mit Gruppe. Meldungen gegen andere Mitglieder bleiben bei der Gruppe. |
| Was darf es? | Verwarnen, Entfernen, Abweisen, jeweils mit interner Notiz und Protokoll, mit denselben Hinweisen für Betroffene wie in der Gruppe (`POST /api/moderation/app-reports/{id}/decision`). |
| Grenzen | Wer an der Meldung beteiligt ist (melden oder gemeldet), entscheidet nicht mit. Alle anderen bekommen 404, auch Gruppen-Admins und -Moderatoren. |
| Admin entfernt | Rückt die Nachfolge wie beim Austritt auf (Moderator, sonst dienstältestes Mitglied), damit keine Gruppe ohne Admin bleibt. Bleibt niemand übrig, wird die Gruppe archiviert. |
| Onboarding | Das Team kommt auch ohne abgeschlossenes Onboarding auf seine Seite und wird dorthin geführt statt ins Onboarding. |

## Warum

- **Lokales Postfach statt Mail-Abkürzung:** Der Ablauf (Token, Ablauf, Einmaligkeit, Sitzungen beenden) ist derselbe wie mit echtem Versand und wird so wirklich getestet. Später fehlt nur ein SMTP-Dienst.
- **Bestätigungspflicht als Vorgabe:** Sie gilt auch lokal, damit der Weg, der später in Betrieb geht, schon heute der geprüfte ist. Tests und besondere Umgebungen können sie abschalten.
- **Gleiche Antworten:** Wer ein Konto erraten will, soll aus Antworten nichts lernen (Zurücksetzen immer 204, ein Linkfehler, Anmeldefehler erst nach dem Passwort).
- **Rolle aus der Konfiguration:** Ein Team, das die Rechte aller prüft, darf nicht über die Oberfläche wachsen. Eine Liste in der Konfiguration ist nachvollziehbar und braucht keine eigene Verwaltung.

## Folgen

- **API:** `POST /api/auth/register` kann jetzt `202` mit `{ confirmationRequired, email }` antworten. Neu: `confirm-email`, `resend-confirmation`, `forgot-password`, `reset-password`, `GET/DELETE /api/dev/mailbox`, `GET /api/moderation/app-reports`, `POST /api/moderation/app-reports/{id}/decision`. Die Nutzerangabe in Antworten trägt `isAppModerator`. Fehlercode `EmailNotConfirmed` (403).
- **Datenbank:** Spalte `AspNetUsers.IsAppModerator` und Tabelle `LocalMails` (Migration `AccountsAndLocalMailbox`).
- **Tests:** `ApiFactory` schaltet die Pflicht per Vorgabe aus (alle bisherigen Tests bleiben einfach), `AccountTests` und `AppModerationTests` prüfen den echten Ablauf. Die E2E-Suite läuft mit Pflicht und bestätigt über das Postfach (`confirmByMail`, `registerViaApi`).
- **Neue Seiten:** `/check-mail`, `/confirm-email`, `/forgot-password`, `/reset-password`, `/dev/mailbox`, `/moderation`, jeweils auf Deutsch und English.

## Bewusst nicht entschieden

- **Echter Mailversand (SMTP).** Eine eigene Entscheidung, sobald WeeOo für andere läuft. Dann auch: Absenderadresse, Zustellbarkeit, Ratenbegrenzung je Adresse.
- **Adresse ändern.** Es gibt noch keine Änderung der E-Mail-Adresse und damit auch keine erneute Bestätigung.
- **Konto löschen und Datenexport.** Weiterhin offen.
- **Zwei-Faktor-Anmeldung** und **Passwort-Wechsel im eingeloggten Zustand** (ohne Mail).
- **Mehr Rechte für das Team** (zum Beispiel App-weit sperren). Heute entscheidet es nur Meldungen gegen Gruppen-Admins.
