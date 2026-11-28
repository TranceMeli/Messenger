# ADR-008: Wechsel der Datenbank von SQLite auf PostgreSQL

Status: Beschlossen am 2026-11-28, in Umsetzung (vor Phase 6, Schritt 6)

## Entscheidung

WeeOo läuft ab jetzt **nur noch mit PostgreSQL**. SQLite entfällt, es gibt keinen Zweig für beide.

| Frage | Entscheidung |
|---|---|
| Welche Datenbank? | PostgreSQL, Treiber Npgsql (`Npgsql.EntityFrameworkCore.PostgreSQL`). Entwickelt und getestet gegen PostgreSQL 19. |
| SQLite daneben? | Nein. Ein Weg, eine Migrationsreihe, eine Suche. Tests laufen gegen echtes PostgreSQL und nicht gegen eine Näherung, damit Fehler, die nur dort auftreten, nicht erst im Betrieb auffallen. |
| Wann? | Jetzt, vor Schritt 6. Schritte 6 bis 9 entstehen damit schon auf PostgreSQL, und nichts muss doppelt umgebaut werden. |
| Lokal | PostgreSQL als Windows-Dienst auf dem Entwicklungsrechner, **ohne Docker**. Docker kommt für das Betriebs-Compose und den Docker-Test in Phase 6, Schritt 8. |

## Warum

- SQLite erlaubt einen Schreiber und damit eine API-Instanz. PostgreSQL ist die Voraussetzung dafür, die API mehrfach zu betreiben.
- Die Suche (Schritt 5) hing an einer SQLite-Eigenheit (FTS5). Je länger wir warten, desto mehr solcher Stellen entstehen (Push-Abos, Einstellungen, spätere Synchronisierung über Geräte).
- Es gibt noch keine Produktivdaten. Eine Umstellung kostet jetzt nur Code, später auch eine Datenübernahme.

## Folgen

- **Migrationen:** Die SQLite-Reihe wird verworfen, es gibt eine frische erste Migration für PostgreSQL (inklusive Erweiterung `unaccent`). Bestehende lokale SQLite-Dateien lassen sich nicht übernehmen.
- **Suche:** FTS5 wird durch PostgreSQL-Volltextsuche ersetzt (`tsvector` mit GIN-Index, von Triggern gepflegt, eigene Konfiguration `weeoo` aus `simple` mit `unaccent`, Präfix-Suche, `ts_headline` für den Auszug). **Bewusst ohne Stemming:** Mit Wortanfängen als Suchbegriff verhält es sich unvorhersehbar, „simple“ ist vorhersagbar und deckt sich mit dem bisherigen Verhalten). Eingabe-Zerlegung und Rechteprüfung bleiben unverändert. Das Verhalten für Nutzer bleibt gleich.
- **Konfiguration:** Die Verbindung kommt aus `ConnectionStrings:Postgres`. Das Passwort liegt nie im Repository: lokal in den .NET-Benutzergeheimnissen des Projekts `Messenger.Api`, im Betrieb in einer Umgebungsvariablen.
- **Tests:** Ein Zugang für Tests aus der Umgebungsvariable `TEST_POSTGRES` (Server, Benutzer, Passwort ohne Datenbankname). Eine Vorlage-Datenbank wird einmal je Lauf migriert, jeder Test klont sie und löscht den Klon danach. Das ist schnell genug für rund 800 Tests.
- **Betriebs-Compose:** Bekommt einen PostgreSQL-Dienst mit Volume. Das Docker-Setup bleibt bis Schritt 8 ungetestet.

## Bewusst nicht entschieden

- **SignalR über mehrere API-Instanzen (Backplane, Redis oder Azure SignalR).** Der Wechsel macht es möglich, aber nicht nötig. Eine eigene Entscheidung, sobald mehrere Instanzen gebraucht werden.
- **Verbindungs-Pooling im Betrieb (PgBouncer), Replikation, Sicherung.** Betriebsthemen für Schritt 8 und danach.
