# ADR-007: Phase 6, Chat-Funktionen ausbauen, Plan

Status: Plan, Entscheidungen 1 bis 4 getroffen (2026-11-26), Schritt 0 noch nicht begonnen

Umfang laut Master-Prompt: Medien, Push, Suche, Archiv, Reaktionen, Antworten, Bearbeiten und Löschen, Einstellungen, Datenschutz. Dazu die Reste aus Phase 5: Emoji-Knopf, Online-Status, angeheftete Chats, Lesebestätigungen abschaltbar.

## Entscheidungen (vom Nutzer)

| Thema | Entscheidung |
|---|---|
| Speicherort der Medien | Dateisystem hinter der Schnittstelle `IMediaStorage` (in Docker als Volume). Ein Wechsel zu S3 ist später ein Austausch der Implementierung. |
| Push | Web Push (VAPID) jetzt, ohne Drittanbieter. FCM und APNs kommen mit Desktop und Mobile in Phase 7 und 8. |
| Suche | Serverseitig mit SQLite FTS5. Mit Ende-zu-Ende-Verschlüsselung (Phase 10) muss sie auf den Client wandern, das ist dort einzuplanen. |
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

0. Mockups: Einstellungen, Medien, Antworten, Reaktionen, Suche, Archiv
1. Bearbeiten, Löschen, Moderator-Löschen
2. Antworten und Reaktionen
3. Medien (Upload, Speicher, Download, Vorschau)
4. Archiv, Anheften, Emoji-Knopf
5. Suche
6. Einstellungen und Datenschutz (Lesebestätigung, Tippanzeige, Zuletzt online)
7. Push (Abo, Versand, Stummschaltung, Einstellungen)
8. Gesamtprüfung, Doku, End-to-End-Tests

Die Reihenfolge ist so gewählt, dass Bearbeiten und Löschen zuerst stehen: Antworten, Reaktionen und Medien bauen auf einer Nachricht auf, die sich ändern kann.

## Bewusst nicht in Phase 6

Ende-zu-Ende-Verschlüsselung (Phase 10, betrifft Suche und Medien), Synchronisierung über Geräte (Phase 9), ein App-weites Moderationsteam, SignalR über mehrere Server-Instanzen.
