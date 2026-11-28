# ADR-007: Phase 6, Chat-Funktionen ausbauen, Plan

Status: Schritt 0 bis 7 und 9 erledigt, Phase 6 ist für die Webversion abgenommen (2026-11-28). Schritt 8 zurückgestellt. Die Datenbank wechselt vor Schritt 6 auf PostgreSQL, siehe [ADR-008](ADR-008-postgresql.md).

Umfang laut Master-Prompt: Medien, Push, Suche, Archiv, Reaktionen, Antworten, Bearbeiten und Löschen, Einstellungen, Datenschutz. Dazu die Reste aus Phase 5: Emoji-Knopf, Online-Status, angeheftete Chats, Lesebestätigungen abschaltbar.

## Entscheidungen (vom Nutzer)

| Thema | Entscheidung |
|---|---|
| Speicherort der Medien | Dateisystem hinter der Schnittstelle `IMediaStorage` (in Docker als Volume). Ein Wechsel zu S3 ist später ein Austausch der Implementierung. |
| Push | Web Push (VAPID) jetzt, ohne Drittanbieter. FCM und APNs kommen mit Desktop und Mobile in Phase 7 und 8. |
| Suche | Serverseitig mit SQLite FTS5 (seit ADR-008 mit PostgreSQL-Volltextsuche). Mit Ende-zu-Ende-Verschlüsselung (Phase 10) muss sie auf den Client wandern, das ist dort einzuplanen. |
| Löschen und Bearbeiten | Löschen für alle als Platzhalter „Nachricht gelöscht“. Bearbeiten innerhalb von 15 Minuten mit Vermerk „bearbeitet“. Meldungen behalten ihre Textkopie (ADR-005). |

## Vorschläge (bitte prüfen)

| Thema | Vorschlag |
|---|---|
| Medien | Bilder und Dateien bis 10 MB, erlaubte Typen als Liste, Prüfung des echten Inhalts statt nur der Endung, Zugriff nur für Mitglieder der Unterhaltung (404 sonst), Vorschaubild für Bilder, keine automatische Ausführung. Antwort mit kurzlebigem Download-Link. |
| Reaktionen | Feste Emoji-Auswahl (6 bis 8), eine Reaktion je Person und Emoji. Zählung pro Nachricht, Echtzeit über das vorhandene `ConversationChanged`/neues Ereignis. |
| Antworten | `ReplyToMessageId` an der Nachricht, im Verlauf ein Zitat mit Sprung zur Originalnachricht. Verweis auf eine gelöschte Nachricht zeigt den Platzhalter. |
| Moderation | Moderatoren können Gruppennachrichten löschen (Recht `DeleteMessages` in der Berechtigungsmatrix). Das Löschen steht im Moderationsprotokoll. |
| Archiv und Anheften | Pro Person und Unterhaltung (`ConversationMembers`): `IsArchived`, `PinnedAt`. Eine neue Nachricht holt einen Chat aus dem Archiv, außer er ist stummgeschaltet. |
| Online-Status | „Zuletzt online“ nur für Personen, die es im Profil freigegeben haben (`showLastSeen` gibt es schon). Kein Echtzeit-Punkt in Gruppen. |
| Datenschutz | Lesebestätigungen und Tippanzeige abschaltbar. Abgeschaltet sieht man auch selbst keine fremden Bestätigungen (wie üblich). Vorgabe: an. |
| Einstellungen | Eigene Seite mit Benachrichtigungen (Push an/aus, Stummschaltung), Datenschutz, Darstellung. Das Mockup dafür fehlt noch und wird in Schritt 0 ergänzt. |
| Push-Inhalt | Ohne Nachrichtentext („Neue Nachricht in …“), weil Push-Dienste Inhalte sehen. Stumme Chats lösen nichts aus. |

## Plan

Jeder Schritt endet mit Tests und einer Freigabe.

0. Mockups: Einstellungen, Medien, Antworten, Reaktionen, Suche, Archiv (erledigt, siehe unten)
1. Bearbeiten, Löschen, Moderator-Löschen (erledigt, siehe unten)
2. Antworten und Reaktionen (erledigt, siehe unten)
3. Medien (Upload, Speicher, Download, Vorschau) (erledigt, siehe unten)
4. Archiv, Anheften, Emoji-Knopf (erledigt, siehe unten)
5. Suche
6. Einstellungen und Datenschutz (Lesebestätigung, Tippanzeige, Zuletzt online)
7. Push (Abo, Versand, Stummschaltung, Einstellungen)
8. Betriebsreife (neu, siehe „Ergänzung: Betriebsreife“): App-weites Moderationsteam, Docker-Test, Virenscan für Anhänge, SECURITY.md. **Zurückgestellt (2026-11-28): WeeOo läuft vorerst nur lokal, der Schritt kommt, wenn ein Betrieb für andere Menschen ansteht.**
9. Gesamtprüfung, Doku, End-to-End-Tests (deckt jetzt auch Schritt 8 ab)

Die Reihenfolge ist so gewählt, dass Bearbeiten und Löschen zuerst stehen: Antworten, Reaktionen und Medien bauen auf einer Nachricht auf, die sich ändern kann.

## Bewusst nicht in Phase 6

Ende-zu-Ende-Verschlüsselung (Phase 10, betrifft Suche und Medien), Synchronisierung über Geräte (Phase 9) und SignalR über mehrere Server-Instanzen (siehe unten). Das App-weite Moderationsteam ist Teil von Schritt 8.

## Schritt 0: Mockups (erledigt)

Zehn neue Boards in `project/`, Nummern 22 bis 31 im Canvas (`canvas.json`), im Stil der Phase-5-Mockups (WeeOo Designsystem, 44-px-Ziele, Zustände nie nur über Farbe). Zwei davon in Dunkel.

| Board | Inhalt |
|---|---|
| 22 `ChatAktionen` | Langer Druck: Reaktionsleiste und Aktionen für eigene und fremde Nachrichten (Moderation), Bearbeiten-Leiste über dem Eingabefeld |
| 23 `ChatAktionenZustaende` | „Für alle löschen?“, Vermerk „bearbeitet“, Platzhalter „Nachricht gelöscht“, Zitat auf Gelöschtes |
| 24 `ChatAntworten` | Zitat in Antworten, Reaktionen unter Nachrichten, Antwort schreiben, „Wer hat reagiert?“ |
| 25 `ChatMedien` | Anhängen, Bild und Datei im Verlauf, Upload mit Fortschritt, Fehler (zu groß, Typ nicht erlaubt) |
| 26 `ChatBildansicht` | Vollbild mit Herunterladen |
| 27 `Suche` | Startansicht mit Verlauf, Treffer nach Chats und Nachrichten mit Hervorhebung, keine Treffer |
| 28 `ChatArchiv` | Angeheftet, Eintrag „Archiviert“, Menü bei langem Druck, Archivansicht mit Hinweis |
| 29 `Einstellungen` | Benachrichtigungen, Datenschutz, Darstellung, Push-Zustände (an, aus, im Browser blockiert, nicht verfügbar), Erklärung zum Abschalten der Lesebestätigungen |
| 30, 31 | Dunkle Varianten von 22 und 29 |

Aus den Mockups ergeben sich Festlegungen, die oben noch nicht standen: Anheften bis zu 3 Chats, archivierte Chats werden mitdurchsucht, Reaktionen bis zu sechs feste Emojis, Reaktionen lassen sich durch erneutes Antippen entfernen, zugelassene Dateitypen werden in den Hinweisen genannt, Einstellungen sind eine eigene Seite mit Eintrag im Profilbereich.

## Schritt 1: Bearbeiten und Löschen (erledigt)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Bearbeiten und Löschen“.

- Umgesetzt wie entschieden: Platzhalter statt Text, Bearbeiten 15 Minuten lang mit Vermerk, Meldungen behalten ihre Kopie.
- Moderatoren und Admins dürfen im Gruppenchat Nachrichten niedrigerer Rollen löschen (`GroupPermission.DeleteMessages`). Das Protokoll ist `Messages.DeletedById`. Eine eigene Tabelle im Moderationsprotokoll wäre nur sinnvoll, wenn Löschungen später begründet oder angefochten werden sollen.
- Gelöscht wird der Text wirklich (nicht nur ausgeblendet). Sehen kann ihn danach nur noch die Moderation, wenn die Nachricht vorher gemeldet wurde.
- Bekannte Lücke: Änderungen an Nachrichten, die älter als die neuesten 50 sind, kommen nach einer Verbindungspause nicht von selbst an. Phase 9 (Synchronisierung) soll das über einen Änderungs-Cursor lösen.
- Abweichung von den Mockups: Die Reaktionsleiste und „Antworten“ im Menü kommen erst mit Schritt 2. Das Menü zeigt bis dahin nur Kopieren, Bearbeiten, Melden und Löschen.

## Schritt 2: Antworten und Reaktionen (erledigt)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Antworten und Reaktionen“.

- Umgesetzt wie vorgeschlagen: Zitat mit Sprung zum Original, sechs feste Emojis, eine Reaktion je Person und Emoji, „Wer hat reagiert?“, Ereignis `ReactionsChanged`.
- Entschieden während der Umsetzung: Reaktionen blockierter Personen zählen für die blockierende Person nicht. Antworten auf Gelöschtes sind nicht möglich, bestehende Zitate zeigen dann nur „Nachricht gelöscht“. Eine Reaktion löst kein „ungelesen“ und keine Hervorhebung in der Chat-Liste aus.
- Datenschutz im Zitat: Ein Zitat zeigt nie Text von vor dem Beitritt des Betrachters (`unavailable`), und der Client hält Zitate bei Bearbeiten und Löschen aktuell, damit gelöschter Text nicht in Antworten stehen bleibt.
- Abweichung vom Mockup: Die Reaktionsleiste sitzt im Dropdown-Menü (Desktop und Touch), nicht in einem Bottom-Sheet. Das Sheet bleibt für die mobile App (Phase 8) vorgesehen.
- Bekannt: Eine Reaktion eines Geräts derselben Person erscheint auf dem anderen über das Ereignis mit kurzer Verzögerung. Reaktionen auf ältere, nicht geladene Nachrichten werden erst beim Laden sichtbar.

## Schritt 3: Medien (erledigt)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Anhänge (Medien)“.

- Entschieden (vom Nutzer): Vorschaubilder auf dem Server mit **SkiaSharp** (MIT-Lizenz, mit nativen Bibliotheken, für Docker `SkiaSharp.NativeAssets.Linux.NoDependencies`). Geschützte Dateien lädt die App **mit Anmeldung als Blob**, statt kurzlebige signierte Links auszugeben. Damit gibt es keinen Link, der sich weitergeben ließe. Der Preis: Der Browser-Cache hilft nicht, die App hält darum die jüngsten 60 Dateien im Speicher.
- Entschieden während der Umsetzung: Eine Nachricht hat höchstens **einen** Anhang. Upload und Nachricht sind **ein Aufruf** (Formular), damit sie gemeinsam entstehen oder gar nicht und die `clientMessageId` die Wiederholung abfängt. Bilder werden **neu kodiert** und verlieren dabei ihre Metadaten (Aufnahmeort), das kostet bei JPEG etwas Qualität (92). Animierte GIFs bleiben unverändert.
- **Nicht umgesetzt:** Video und Audio (die Mockups sprachen von „Foto oder Video“, der Plan nur von Bildern und Dateien), mehrere Dateien je Nachricht, Ziehen und Ablegen. Der Tipp „Datei wählen“ deckt Dokumente ab.
- **Nicht getestet:** Die Docker-Dateien (neu: Volume-Pfad `/data/media`, nginx `client_max_body_size 12m`), wie bisher. SkiaSharp unter Linux ist damit ungeprüft.
- **Betrieb:** Ein Virenscan fehlt bewusst (siehe messaging.md). Der Medienordner gehört in die Datensicherung, sonst zeigen wiederhergestellte Nachrichten ins Leere.
- Abweichung vom Mockup: Die Auswahl „Foto oder Video“ heißt „Foto wählen“. Die Bildansicht hat keinen Wischen-zum-Schließen-Gestus, der gehört zur mobilen App (Phase 8).

## Schritt 4: Archiv, Anheften und Emoji-Knopf (erledigt)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Archiv, Anheften und Emoji“.

- Umgesetzt wie vorgeschlagen: pro Person und Chat, bis zu 3 Anheftungen, eine neue Nachricht holt einen Chat aus dem Archiv zurück, außer er ist stumm.
- Entschieden während der Umsetzung: **Archivieren löst die Anheftung, Anheften holt aus dem Archiv.** Eine Nachricht von einer blockierten Person holt den Chat nicht zurück, eigene Nachrichten schon (auch bei Stummschaltung). Archivierte Chats zählen nicht fürs Badge. Verlassene Gruppen belegen keinen Anheft-Platz.
- **Abweichung vom Mockup:** Die Aktionen liegen in einem Dropdown-Menü (Rechtsklick, Knopf bei Hover, Menü im Chat-Kopf), nicht in einem Bottom-Sheet bei langem Druck. Das Sheet gehört zur mobilen App (Phase 8). „Archiviert“ hat keine eigene Adresse, es ist eine Ansicht der Liste.
- **Emoji-Knopf** ohne Zusatzpaket: rund 70 häufige Zeichen in vier Kategorien. Eine Suche und alle weiteren Zeichen gibt es nicht, dafür die Emoji-Tastatur des Systems.
- **Noch offen aus Phase 5:** „Zuletzt online“ und abschaltbare Lesebestätigungen kommen mit Schritt 6 (Einstellungen und Datenschutz).
- Gefunden beim Bauen: Die Rückmeldung zu Aktionen darf nicht an der Listenzeile hängen. Wer archiviert, entfernt die Zeile sofort, und ein Ereignis der Zeile käme nie an. Die Meldung liegt jetzt im Store.

## Schritt 5: Suche (erledigt)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Suche“.

- Umgesetzt wie entschieden: serverseitig mit SQLite FTS5, Treffer mit Auszug und Markierung, Sprung zur Nachricht.
- Entschieden während der Umsetzung: **Archivierte Chats werden mitdurchsucht**, gelöschte Nachrichten und Nachrichten blockierter Personen nie, und nur ab dem Beitritt des Nutzers. Der **Dateiname** zählt zur Suche. Der Suchbegriff wird in Wörter zerlegt und nie roh an den Index gegeben.
- **Der Verlauf der Suchbegriffe** liegt nur im `sessionStorage` des Tabs (wie die Entwürfe): Was jemand sucht, gehört nicht dauerhaft in den Browser.
- **Der Index ist reines SQL** (Migration mit `CREATE VIRTUAL TABLE` und Triggern) und kein Teil des EF-Modells. Er bleibt dadurch auch dann aktuell, wenn Daten außerhalb der API geändert werden.
- Der Sprung aus der Suche lädt bis zu 40 Seiten nach. Weiter zurückliegende Nachrichten sind erreichbar, aber nicht in einem Schritt (Grenze der Seiten-Paginierung, kein „Verlauf um Nachricht laden“).
- **Phase 10:** Mit Ende-zu-Ende-Verschlüsselung geht die Suche auf den Client über.

## Schritt 6: Einstellungen und Datenschutz (erledigt)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Datenschutz-Einstellungen“.

- Umgesetzt wie im Mockup: Lesebestätigungen und Tippanzeige abschaltbar (Vorgabe an), „Zuletzt online“ nach Profilfreigabe, Einstellungsseite mit Darstellung und Stummen Chats.
- Entschieden während der Umsetzung: **Beide Schalter wirken in beide Richtungen**, wie bei den Lesebestätigungen im Mockup beschrieben, und der Server setzt sie durch.
- **Geteilter Lesezeiger** (`LastReadSharedSeq`) statt Berechnung zur Anzeigezeit: So bleiben schon gesendete Bestätigungen bestehen („Bereits gesendete Bestätigungen bleiben bestehen“ laut Mockup). Preis: Beim Wiedereinschalten springt der Zeiger beim nächsten Lesen vor und deckt auch Nachrichten ab, die in der Zwischenzeit gelesen wurden.
- „Zuletzt online“ **auf den Tag genau**, aus `Device.LastSeenAt` (kein neuer Schreibzugriff je Anfrage). Es erscheint in der Mitgliederliste, nicht im privaten Chat-Kopf.
- **Push** hat auf der Seite nur einen Hinweis. Der Schalter kommt mit Schritt 7.
- Gefunden beim Bauen: Die Serveruhr muss auf Mikrosekunden gerundet sein (`MicrosecondTimeProvider`), sonst weicht eine Zeit in der Antwort von der gelesenen ab (ADR-008).

## Schritt 7: Push (erledigt, nur Web)

Einzelheiten in [messaging.md](../architecture/messaging.md), Abschnitt „Push-Mitteilungen (Web Push)“.

- Umgesetzt wie entschieden: Web Push mit VAPID, ohne Drittanbieter, ohne Nachrichtentext, stumme Chats lösen nichts aus. FCM und APNs bleiben bei Desktop und Mobile (zurückgestellt).
- Entschieden während der Umsetzung: **Das Abonnement gehört zum Gerät.** Abmelden oder Widerrufen löscht es. **Push ist pro Gerät an oder aus**, ohne Schalter am Konto, wie im Mockup („Auf diesem Gerät“).
- **Zustellung im Hintergrund** über eine Warteschlange, damit Push das Senden nie stört. **Die Adresse des Abonnements wird gegen bekannte Push-Dienste geprüft** (der Server ruft sie selbst auf).
- **Offenes Fenster, keine Mitteilung:** Ist WeeOo sichtbar, unterdrückt der Service Worker sie, der Chat zeigt die Nachricht schon.
- **Schlüssel:** `npm run push:keys` legt sie als Benutzergeheimnis an und zeigt nur den öffentlichen. Im Betrieb kommen sie als Umgebungsvariablen (Schritt 8).
- **Grenze:** Die Bibliothek sendet das ältere VAPID-Format. Safari ist ungeprüft. Die Anzeige einer echten Mitteilung ist von Hand zu prüfen.
- Gefunden beim Bauen: Der Test-Browser meldet Mitteilungen als „blockiert“, deshalb deckt ein Unit-Test die Zustände „an“ und „aus“ ab.

## Schritt 9: Gesamtprüfung (erledigt)

Der vollständige Bericht mit Bildern steht in [abnahme-phase-6.md](../abnahme-phase-6.md).

- Geprüft mit allen drei Suiten, einem Abnahme-Durchgang mit vier Konten (Bilder in Hell, Dunkel und Handybreite) und einer automatischen Prüfung der Barrierefreiheit (axe, WCAG 2.1 A und AA).
- **Sieben Befunde, alle behoben** (Kontrast von drei Gruppenfarben, Namen von Listenzeile und Zitat, eine auf dem Handy aus dem Bild laufende Antwort, die dreizeilige Navigation, ein doppelter Fokusrahmen im Suchfeld, eine beim Laden verlorene Nachricht). Zwei davon betreffen das Verhalten: die Gruppenfarben weichen leicht vom Design System ab, und der Verlauf holt nach dem Laden nach.
- **Bleibt offen:** echte Mitteilung von Hand, Safari, Handprüfung mit Screenreader, Last, Docker. Siehe Bericht.

## Ergänzung: Betriebsreife (Schritt 8, entschieden am 2026-11-27)

**Zurückgestellt am 2026-11-28.** WeeOo läuft vorerst nur lokal auf dem Entwicklungsrechner. Schritt 8 wird erst gebaut, wenn andere Menschen die App nutzen sollen. Bis dahin bleiben Docker-Dateien (jetzt mit PostgreSQL-Dienst, siehe ADR-008), Virenscan, App-weites Moderationsteam und SECURITY.md offen, und die Gesamtprüfung (Schritt 9) läuft ohne sie.

Vier Punkte, die bisher als „nicht eingeplant“ geführt wurden, sind nötig, sobald andere Menschen als wir die App benutzen. Sie stehen als eigener Schritt am Ende von Phase 6, vor der Gesamtprüfung, damit diese sie mit prüft.

| Punkt | Warum nötig | Umfang |
|---|---|---|
| **App-weites Moderationsteam** | Meldungen gegen Admins einer Gruppe kann heute niemand entscheiden (ADR-004, Phase-4-Grenze). Ohne Team bleiben sie liegen. | Neue App-Rolle (nicht an eine Gruppe gebunden), Rechtematrix dafür, Seite mit Meldungen gegen Admins und schweren Fällen, Entscheidung mit Protokoll, Hinweis an Betroffene wie bei Gruppen-Moderation. Wie die Rolle vergeben wird (Konfiguration, Seed, später Verwaltung), ist beim Beginn zu klären. |
| **Docker-Dateien testen** | `docker-compose.yml`, Dockerfiles und nginx sind seit Phase 1 ungetestet. Neu seit Phase 6: Medienordner, Upload-Grenze, SkiaSharp unter Linux. | Compose wirklich starten und Anmeldung, Chat in Echtzeit (WebSocket durch nginx), Upload, Bildvorschau und Neustart mit Daten im Volume prüfen. Fehler beheben, Anleitung nachführen. Braucht Docker auf dem Rechner. |
| **Virenscan für Anhänge** | Die Typprüfung verhindert falsche Typen, aber ein präpariertes PDF oder Office-Dokument bleibt eines. | Scanner hinter einer Schnittstelle (`IMalwareScanner`), Standard ClamAV als eigener Dienst im Compose-Verbund. Ein positiver Befund lehnt den Upload ab, ein nicht erreichbarer Scanner ist eine Konfigurationsfrage (blockieren oder durchlassen), die beim Bau entschieden wird. Aus bleibt möglich. |
| **SECURITY.md** | Es gibt keinen festen Meldeweg für Sicherheitslücken. | Kurze Datei mit Kontakt, Ablauf und Erwartung an Antwortzeiten. **Offen: Der Kontakt (E-Mail) kommt vom Nutzer und wird nicht erfunden.** |

**Bewusst nicht gebaut: SignalR über mehrere Server-Instanzen.** Solange SQLite die Datenbank ist (ein Schreiber), läuft die API ohnehin als eine Instanz, und der Hub braucht keinen Backplane. Er wird nötig, wenn die Datenbank gewechselt wird (zum Beispiel PostgreSQL) und die API mehrfach laufen soll. Das ist dann eine eigene Entscheidung (Redis oder Azure SignalR), die zusammen mit dem Datenbankwechsel fällt, und steht hier nur als Abhängigkeit.

