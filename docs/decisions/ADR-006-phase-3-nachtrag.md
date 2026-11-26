# ADR-006: Nachtrag zu Phase 3 – Matching-Einstellungen und Interessen vorschlagen

Status: angenommen (2026-11-26)

ADR-004 hat zwei Reste aus Phase 3 offen gelassen. Beide werden hier geschlossen, bevor Phase 6 beginnt.

## 1. Matching-Einstellungen nach dem Onboarding

- **Eigene Seite „Matching“** (`/matching`, Eintrag in der Hauptnavigation, Mockup 9 in `project/Praef.dc.html`). Sie bündelt Interessen, Ziele und Präferenzen auf einer Seite. Das Onboarding bleibt ein geführter Ablauf mit denselben Bausteinen.
- **Gemeinsame Bausteine statt Kopien.** `InterestPicker` und `MatchingPreferencesForm` werden aus den Onboarding-Ansichten herausgelöst und von beiden Orten genutzt.
- **Pausieren.** Der Schalter „Neue Zuordnungen erlauben“ (`allowAssignments`) gehört in die Seite. Wer ihn ausschaltet, verlässt keine Gruppe, bekommt aber keine neue (Erklärtext am Schalter).
- **Speichern pro Abschnitt.** Jeder Abschnitt hat einen eigenen Speichern-Knopf mit Rückmeldung. So geht beim Ändern eines Abschnitts nichts verloren, wenn ein anderer einen Fehler meldet.
- Mindestens 3 Interessen gelten weiter (`MIN_INTERESTS`), auch nach dem Onboarding.

## 2. Interessen vorschlagen

**Entscheidung: Automatische Freigabe ab 3 verschiedenen Vorschlagenden.** Es gibt noch kein App-weites Team (siehe ADR-004), das Vorschläge prüfen könnte. Statt einer Freigabeliste, die niemand pflegt, entscheidet die Gemeinschaft und ein Grundfilter schützt vor Missbrauch.

- **Ausstehend ist privat.** Ein Vorschlag ist nur für die vorschlagende Person sichtbar („Wird geprüft“), lässt sich nicht auswählen und hat kein Matching-Gewicht (ADR-003, unverändert).
- **Gleiche Namen zählen zusammen.** Der Schlüssel (`Key`) entsteht aus dem Namen (Kleinbuchstaben, Umlaute und ß umgeschrieben, Leerzeichen zu `-`). Wer „Brettspiele“ vorschlägt, wenn es das schon gibt, bekommt den Hinweis darauf. Schlägt eine weitere Person denselben Namen vor, zählt das als Unterstützung.
- **Freigabe.** Sobald 3 verschiedene Personen dasselbe Interesse vorgeschlagen haben, wird es `Approved` und erscheint für alle im Katalog. Die Vorschlagenden müssen es trotzdem selbst auswählen.
- **Grundfilter.** 2–60 Zeichen, nur Buchstaben, Ziffern, Leerzeichen und `- & . + '`, nicht nur Ziffern, keine Einträge aus einer kleinen Sperrliste. Gewählt wird eine bestehende Kategorie.
- **Begrenzungen.** Höchstens 5 ausstehende Vorschläge pro Person, Rate-Limit pro Nutzer (`RateLimiting:SuggestionPermitLimit`, Standard 10 pro Stunde).
- **Datenmodell.** Neue Tabelle `InterestSuggestions` (Interesse, Person, Zeitpunkt, eindeutig pro Paar). `Interest.SuggestedByUserId` bleibt der erste Vorschlagende.
- **Schnittstellen.** `POST /api/catalog/interests/suggestions` (Antwort mit Ergebnis `Created`, `Supported`, `Approved`, `AlreadyExists`, `AlreadyPending`), `GET /api/catalog/interests/suggestions` (eigene ausstehende Vorschläge).

### Bewusst offen

- **Mehrere Konten eines Menschen** können die Schwelle allein erreichen. Das ist nur ein Katalogeintrag ohne Wirkung auf andere außer einem zusätzlichen Chip. Spätere Abhilfe: Mindestalter des Kontos oder abgeschlossenes Onboarding verlangen.
- **Die Sperrliste ist ein Grundschutz**, kein Ersatz für Moderation. Ein App-weites Team mit Freigabeliste bleibt eine mögliche spätere Ergänzung.
- **Kein Ablehnen und Zurückziehen.** `Rejected` bleibt reserviert. Ein Vorschlag lässt sich vorerst nicht zurücknehmen.
