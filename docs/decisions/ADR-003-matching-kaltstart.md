# ADR-003: Matching, Kaltstart und neue Gruppen

Status: festgelegt (2026-11-25)

## Entscheidungen

| Thema | Entscheidung |
|---|---|
| Kaltstart | Existiert keine passende Gruppe, legt die Matching-Engine automatisch eine neue an |
| Mindestgröße einer neuen Gruppe | 4 Mitglieder (`Matching:MinGroupSize`, änderbar). Der Prompt nennt 3–5 für kleine Gesprächsgruppen |
| Zeitpunkt des Matchings | **Hintergrundjob** (`BackgroundService`), kein Matching im Onboarding-Request |
| Gruppennamen | Automatisch aus den zwei stärksten gemeinsamen Interessen, z. B. „Gaming & Zeichnen“. Admins können später umbenennen (Phase 4) |
| Eigene Interessen | Zuerst nur für den Vorschlagenden sichtbar, für alle erst nach Freigabe. Ohne Matching-Gewicht, bis sie freigegeben sind. Freigabe: automatisch ab drei verschiedenen Vorschlagenden, siehe [ADR-006](ADR-006-phase-3-nachtrag.md) |
| Mindestangabe im Onboarding | 3 Interessen. Ziele und Präferenzen sind optional |
| Testdaten | Der Entwicklungs-Seed bekommt zusätzliche Testprofile, damit Gruppenbildung lokal sichtbar ist |

## Konsequenzen

- Eine Gruppe braucht mehrere Menschen. Ein einzelner neuer Nutzer kann sie nicht allein gründen. Es gibt daher den Zwischenzustand **„Wird zugeordnet“**: Der Nutzer ist im Pool und hat noch keine Gruppe.
- Durch den Hintergrundjob dauert die Zuordnung bis zum nächsten Lauf. Die Oberfläche zeigt bis dahin den Zwischenzustand und fragt den Status ab. Echtzeit-Benachrichtigung folgt mit SignalR in Phase 5.
- „Automatische Zuordnung ohne Bestätigung“ (Prompt 2.5) bleibt erfüllt.

## Technische Eckpunkte des Hintergrundjobs

- Läuft im API-Prozess als `BackgroundService`, Intervall konfigurierbar (`Matching:RunIntervalSeconds`, Startwert 60).
- Jeder Lauf ist **idempotent** und verarbeitet den Pool in einer Transaktion. Zwei parallele Läufe dürfen keine doppelten Gruppen erzeugen (ein Lauf gleichzeitig, abgesichert durch Sperre).
- Die Engine selbst bleibt reine Logik ohne Datenbankzugriff. Der Job lädt Daten, ruft die Engine auf und speichert das Ergebnis.
- Tests starten den Lauf direkt über den Service, nicht über die Zeitschaltung.
- Bei mehreren API-Instanzen (später, wenn SQLite ersetzt wird) braucht der Job eine verteilte Sperre. Das wird dann neu bewertet.
