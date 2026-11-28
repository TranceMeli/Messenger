# Abnahme Phase 6 (Webversion)

Stand: 2026-11-28, nach den Schritten 1 bis 7. Schritt 8 (Betriebsreife) ist zurückgestellt, WeeOo läuft vorerst nur lokal.

Dieser Bericht fasst die Gesamtprüfung von Phase 6 zusammen (Schritt 9 in [ADR-007](decisions/ADR-007-phase-6-chat-funktionen.md)): Was geprüft wurde, was dabei gefunden und behoben wurde, was offen bleibt und was noch von Hand zu prüfen ist. Die Bilder liegen in `docs/abnahme/phase-6/`, die Rohergebnisse des Durchgangs in `docs/abnahme/phase-6/ergebnis.json`.

## Ergebnis in Kürze

| Prüfung | Ergebnis |
|---|---|
| Backend-Tests (xUnit gegen PostgreSQL) | 844 von 844 bestanden |
| Frontend-Tests (Vitest) | 567 von 567 bestanden |
| End-to-End-Tests (Playwright, mehrere Browser, Echtzeit) | 33 bestanden, 2 übersprungen (Bilderzeugung und Abnahme-Durchgang laufen nur auf Wunsch) |
| Abnahme-Durchgang mit Bildern | 13 von 13 Schritten ohne Befund |
| Barrierefreiheit (axe, WCAG 2.1 A und AA) | 0 Verstöße auf 13 Ansichten in Hell, Dunkel und Handybreite |
| Typprüfung (vue-tsc) | ohne Fehler |

**Gesamturteil:** Phase 6 ist für die Webversion abnahmefähig. Die Prüfung hat sieben Fehler gefunden, alle sind behoben und durch Tests abgesichert (Abschnitt „Befunde“). Offen sind Dinge, die sich nicht automatisch prüfen lassen oder bewusst zurückgestellt sind (Abschnitt „Offen und ehrlich“).

## Was Phase 6 umfasst

| Schritt | Inhalt |
|---|---|
| 1 | Nachrichten bearbeiten (15 Minuten) und für alle löschen, Moderatoren löschen fremde Nachrichten niedrigerer Rolle |
| 2 | Antworten mit Zitat und Reaktionen |
| 3 | Bilder und Dateien (Typprüfung am Inhalt, Vorschau, Anmeldung zum Laden) |
| 4 | Archiv, Anheften (bis zu drei) und Emoji-Knopf |
| 5 | Suche in Chats, Namen und Dateinamen |
| 6 | Einstellungen und Datenschutz: Lesebestätigungen und Tippanzeige abschaltbar, „Zuletzt online“ auf den Tag genau |
| 7 | Push-Mitteilungen (Web Push, ohne Nachrichtentext) |
| ADR-008 | Wechsel der Datenbank von SQLite auf PostgreSQL |

## Der Durchgang

Ein automatischer Durchgang mit vier Konten (`apps/web/e2e/abnahme-phase-6.spec.ts`) legt Inhalte an, bedient die Oberfläche wie ein Mensch und hält Bilder und Ergebnisse fest. Ein Schritt, der scheitert, bricht ihn nicht ab, er steht als Befund im Ergebnis. Wiederholen mit:

```powershell
$env:ABNAHME = '1'; npx playwright test abnahme-phase-6
```

| Schritt | Geprüft | Ergebnis |
|---|---|---|
| Antworten | Antwort mit Zitat über das Nachrichtenmenü | bestanden |
| Bearbeiten | Eigene Nachricht ändern, Vermerk „bearbeitet“ | bestanden |
| Chat-Inhalt | Text, Zitat, Reaktionen, Gelöscht-Platzhalter und Bild sind sichtbar | bestanden |
| Bildansicht | Öffnet und schließt mit Escape | bestanden |
| Suche | Strg+K, Treffer mit Markierung, Sprung zur Nachricht | bestanden |
| Liste | „Angeheftet“ und „Archiviert“ | bestanden |
| Einstellungen | Datenschutz, Darstellung und Push-Zustand sichtbar | bestanden |
| Tastatur | Schalter per Tab erreichbar, mit der Leertaste bedienbar | bestanden |
| Zuletzt online | Nur beim Mitglied, das es freigegeben hat | bestanden |
| Handy (3 Ansichten) | Kein waagerechtes Scrollen | bestanden |
| Handy, Zitat | Antwort mit Zitat bleibt im Bild | bestanden |

## Bilder

Alle Bilder entstanden im Durchgang. Breite 1280 Pixel (Desktop) oder 375 Pixel (Handy).

### Chat, Suche und Liste

| | |
|---|---|
| ![Chat, hell](abnahme/phase-6/01-chat-hell.png) | ![Bildansicht](abnahme/phase-6/02-bildansicht.png) |
| 1. Chat mit Zitat, Reaktion, gelöschter Nachricht, Bild, „bearbeitet“ | 2. Bildansicht |
| ![Suche](abnahme/phase-6/03-suche-treffer.png) | ![Liste mit Archiv](abnahme/phase-6/04-liste-hell.png) |
| 3. Suche mit markiertem Treffer | 4. Liste mit „Angeheftet“ und „Archiviert“ |

### Einstellungen und Gruppe

| | |
|---|---|
| ![Einstellungen, hell](abnahme/phase-6/05-einstellungen-hell.png) | ![Gruppe, hell](abnahme/phase-6/06-gruppe-mitglieder-hell.png) |
| 5. Einstellungen (Push im Zustand „Im Browser blockiert“, wie ihn der Test-Browser meldet) | 6. Mitglieder mit „heute online“ nur bei Bea |

### Dunkelmodus

| | |
|---|---|
| ![Chat, dunkel](abnahme/phase-6/07-chat-dunkel.png) | ![Liste, dunkel](abnahme/phase-6/08-liste-dunkel.png) |
| 7. Chat | 8. Liste |
| ![Einstellungen, dunkel](abnahme/phase-6/09-einstellungen-dunkel.png) | ![Gruppe, dunkel](abnahme/phase-6/10-gruppe-dunkel.png) |
| 9. Einstellungen | 10. Gruppe |

### Handy

| | | |
|---|---|---|
| ![Liste, Handy](abnahme/phase-6/11-liste-mobil.png) | ![Chat, Handy](abnahme/phase-6/12-chat-mobil.png) | ![Einstellungen, Handy](abnahme/phase-6/13-einstellungen-mobil.png) |
| 11. Liste | 12. Chat mit Zitat | 13. Einstellungen |

Weitere Bilder früherer Schritte entstehen in den End-to-End-Tests (`CHAT_SHOTS=<Ordner>`) und liegen in `apps/web/reports/`.

## Befunde und ihre Behebung

Gefunden beim Durchgang, bei der Bildkontrolle und bei der automatischen Prüfung der Barrierefreiheit.

| Nr. | Befund | Ursache | Behebung |
|---|---|---|---|
| 1 | **Zu wenig Kontrast bei drei Gruppenfarben** (Technologie 4,3, Kreativität 4,1, Projekte 4,3 zu 1; verlangt sind 4,5) | Weiße Initialen auf den Farben des Design Systems | Die drei Hintergründe sind einen Hauch dunkler (jetzt 4,6 bis 4,7), Farbton gleich. **Abweichung vom Design System, Abschnitt 8.** |
| 2 | **Name der Listenzeile passt nicht zum sichtbaren Text** (WCAG 2.5.3) | `aria-label` mit Titel und Zusatz, sichtbar sind auch Zeit und Vorschau | Kein eigenes `aria-label` mehr, der Name entsteht aus dem Sichtbaren. Die Zahl der Ungelesenen hat ihr Wort („ungelesen“) für Screenreader. |
| 3 | **Zitat in einer Antwort: Kontrast und Name** | Graue Schrift auf der gelben Blase, `aria-label` weicht vom Sichtbaren ab | Dunklere Schrift, Name aus dem Sichtbaren plus verstecktem „, zur Nachricht springen“. |
| 4 | **Handy: Antwort mit Zitat lief aus dem Bild** (links abgeschnitten) | Die Blase konnte nicht schmaler werden als der einzeilige Zitattext | `max-w-full` an den Blasen, das Zitat wird gekürzt. Neuer Prüfschritt „Handy, Zitat“. |
| 5 | **Handy: Hauptnavigation in drei Zeilen** (über 200 Pixel) | Mit „Einstellungen“ sechs Einträge, die umbrachen | Eine Zeile, wischbar. |
| 6 | **Suchfeld mit doppeltem Fokusrahmen** | Die globale Fokusregel (`:focus-visible`) steht außerhalb der Tailwind-Ebenen und schlug `outline-none` | `outline-none!` am Feld, der Rahmen um das ganze Feld bleibt. |
| 7 | **Nachricht ging verloren, wenn sie während des Ladens eintraf** (selten, aber echt: etwa direkt nach dem Neuladen der Seite) | Ereignisse für einen noch nicht geladenen Verlauf wurden verworfen, die Antwort davor kannte die Nachricht noch nicht | Nach dem Laden und beim ersten Verbinden holt ein Abruf nach der letzten Nummer nach. Zwei neue Tests. Die End-to-End-Prüfung, die daran gelegentlich scheiterte, lief danach zehnmal in Folge grün. |

Weitere Fehler, die auf dem Weg zur Abnahme in den Schritten 5 bis 7 gefunden und behoben wurden (Einzelheiten in den ADRs):

- Eine veraltete Serverantwort konnte eine Löschung oder Bearbeitung im Chat zurückdrehen (jetzt gilt „gelöscht“ endgültig, ein älterer Text überschreibt keinen neueren).
- Die Serveruhr rechnete genauer als PostgreSQL (Mikrosekunden), eine Zeit in der Antwort wich von der gelesenen ab.
- Ein früherer Eintrag in ADR-007 war durch einen Fehler beim Schreiben beschädigt und wurde repariert.

## Offen und ehrlich

Was diese Abnahme **nicht** belegt:

| Thema | Stand |
|---|---|
| **Echte Mitteilung auf dem Bildschirm** | Nicht automatisch prüfbar (Test-Browser können Mitteilungen weder erlauben noch beim Push-Dienst abonnieren). Geprüft sind Versand gegen einen lokalen Push-Dienst, Zustellungsregeln und Oberfläche. Die Testmitteilung wurde vom Auftraggeber auf dem eigenen Rechner gesehen. Dass eine Mitteilung bei einer Nachricht aus einem zweiten Konto erscheint, ist noch nicht von Hand bestätigt. |
| **Safari und iOS bei Push** | Ungeprüft. Die Bibliothek sendet das ältere VAPID-Format, das Chrome, Edge und Firefox verstehen. |
| **Andere Browser** | Alle Läufe mit Chromium. Firefox und Safari sind nicht geprüft. |
| **Screenreader von Hand** | Nur automatisch (axe findet erfahrungsgemäß rund ein Drittel der Probleme). Tastaturbedienung ist nur für die Einstellungen geprüft. |
| **Last und große Datenmengen** | Nicht gemessen (Suche, Chat-Liste, Warteschlange für Push). |
| **Docker und Compose** | Seit dem Wechsel auf PostgreSQL angepasst, aber nicht gestartet (Docker ist nicht installiert). Zurückgestellt mit Schritt 8. |
| **Betriebsreife** | Zurückgestellt: App-weites Moderationsteam, Virenscan für Anhänge, `SECURITY.md`, HTTPS. |
| **Mehrere Geräte** | Bekannte Lücke: Bearbeitungen und Löschungen von Nachrichten, die älter sind als die 50 neuesten, kommen nach einem Verbindungsabbruch nicht an. Das löst die Synchronisierung über Geräte (Phase 9). |
| **Handy-Navigation** | Wischbar, aber die hinteren Einträge sind im Bild nicht zu sehen. Die Handy-App (Phase 8) bekommt eine eigene Navigation. |
| **Verschlüsselung** | Nicht Teil von Phase 6. Suche und Medien-Verarbeitung laufen auf dem Server und müssen mit Ende-zu-Ende-Verschlüsselung (Phase 10) auf den Client wandern. |

## Zur Handprüfung empfohlen

Dinge, die ein Mensch mit eigenen Augen prüfen sollte, weil Automatik sie nicht abdeckt:

1. **Push** (Chrome, Edge oder Firefox): Einstellungen, Push einschalten, „Testmitteilung senden“. Dann aus einem zweiten Konto in einen gemeinsamen Chat schreiben, während der Browser nicht im Vordergrund ist. Ein Klick auf die Mitteilung soll den Chat öffnen. Bei offener, sichtbarer App darf keine erscheinen.
2. **Tastatur und Screenreader:** Chat-Liste, Nachrichtenmenü, Suche und Bildansicht ohne Maus bedienen. Mit einem Screenreader prüfen, ob Nachrichten, Status und Zeilen sinnvoll vorgelesen werden.
3. **Zwei Browser-Fenster:** Echtzeit mit zwei Konten (Tippen, Lesebestätigung, Löschen), danach Lesebestätigungen bei einem Konto ausschalten und das Verhalten bei beiden ansehen.
4. **Echtes Telefon** im selben Netz (Adresse des Rechners, API und Web erreichbar machen): Wirkung der Handy-Ansicht jenseits der 375 Pixel des Tests.

## Zusammenhang

- Plan und Entscheidungen: [ADR-007](decisions/ADR-007-phase-6-chat-funktionen.md), [ADR-008](decisions/ADR-008-postgresql.md)
- Technische Einzelheiten: [Chat und Nachrichten](architecture/messaging.md), [UML-Diagramme](architecture/uml-diagramme.md) (Abschnitte 23 und 24 zu Phase 6)
- Gesamtdokumentation: [documents.md](documents.md)
