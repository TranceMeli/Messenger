# ADR-009: Sprachumschaltung Deutsch und English

Status: Beschlossen und umgesetzt am 2026-11-30 (nach Phase 6)

## Entscheidung

WeeOo gibt es jetzt auf **Deutsch** und **English**. Die Sprache lässt sich im Kopf jeder Seite (Auswahlfeld) und unter
„Einstellungen“ wählen und gilt sofort, ohne Neuladen. Deutsch bleibt die Quellsprache.

| Frage | Entscheidung |
|---|---|
| Name der Auswahl | „Sprache“ mit den Einträgen **Deutsch** und **English**. Eine Region (Land) gibt es nicht: Datum, Uhrzeit und Zahlen folgen der Sprache (`de-DE`, `en-GB`). |
| Bibliothek? | Keine. Ein kleines eigenes Paket `@weeoo/i18n` (rund 100 Zeilen): reaktive Sprache, `t(schlüssel, werte)`, Mehrzahl über `|`, Datums- und Zahlenformate. Zwei Sprachen und flache Texte brauchen keine Bibliothek mit Nachrichten-Syntax, Laufzeitkompiler und 30 KB Bundle. |
| Wo liegen die Texte? | Je Bereich eine Datei `apps/web/src/i18n/messages/<bereich>.ts` mit deutscher und englischer Fassung nebeneinander (`area(de, en)`). TypeScript verlangt dieselben Schlüssel in beiden. Gemeinsame Pakete (`validation`, `api-client`, `ui`) führen ihre wenigen Texte selbst. |
| Startsprache | Gemerkte Wahl, sonst Sprache des Browsers (Deutsch oder English), sonst **English** als internationale Vorgabe. In Tests ist es Deutsch. |
| Wo gemerkt? | Im Browser (`localStorage`, Schlüssel `weeoo.locale`) und im Profil (`language`). Wer in diesem Browser nie gewählt hat, übernimmt nach der Anmeldung die Sprache aus dem Profil. So bleibt sie über Geräte gleich. Wer hier gewählt hat, dessen Wahl gilt und geht ins Profil. |
| Server | Der Client schickt die Sprache bei jeder Anfrage als `Accept-Language`. Der Server übersetzt **am Rand** (Filter `LocalizeProblemsFilter`) alle Fehlertexte aus einer Tabelle (`ServerTexts`). Der Quelltext der Meldungen bleibt Deutsch. Unbekannte Texte erscheinen unverändert auf Deutsch. |
| Mitteilungen | Die Sprache aus dem Profil kommt als `lang` in die Push-Nachricht. Der Service Worker setzt den festen Satz („Tippe, um sie zu lesen.“ / „Tap to read it.“) in dieser Sprache. |

## Warum

- **Eigenes Paket statt Bibliothek:** Weniger Abhängigkeiten und kein neues Konzept für Mitwirkende. Was fehlt (Gender, Kontextvarianten, mehr als zwei Pluralformen), braucht WeeOo heute nicht.
- **Flache Schlüssel:** Sie lassen sich suchen, sortieren und vergleichen. Ein Test prüft, dass beide Sprachen dieselben Schlüssel und Platzhalter haben, dass nichts leer ist und dass nichts unübersetzt blieb.
- **Übersetzung am Rand statt Fehlercodes:** Die Dienste liefern bereits deutsche Texte, und die Oberfläche zeigt sie unverändert. Zwei Schichten umzubauen (jeder Dienst gibt Codes zurück, jeder Client übersetzt) wäre viel Arbeit für denselben Nutzen. Ein Test liest den Quelltext und verlangt für **jede** Meldung eine englische Fassung, sodass eine neue Meldung ohne Übersetzung sofort auffällt.
- **Profil und Browser:** Die Sprache soll auch ohne Konto (Anmeldeseite) funktionieren, aber für Meldungen und Mitteilungen auch auf dem Server bekannt sein.

## Folgen

- **Katalog:** Kategorien, Interessen und Ziele kommen als deutsche Namen aus der Datenbank. Für English übersetzt der Client sie über eine feste Tabelle (`lib/catalog.ts`). Eigene Interessen-Vorschläge von Mitgliedern erscheinen so, wie sie eingegeben wurden.
- **Gruppennamen** entstehen bei der Bildung aus den deutschen Namen der gemeinsamen Interessen („Musik & Fotografie“) und bleiben, wie sie gespeichert sind. Gruppen lassen sich später umbenennen.
- **Gespeicherter Text:** Das Zitat einer Nachricht, die nur ein Foto ist, heißt „Foto“ oder „Photo“ je nach Sprache des Lesers. Der Text einer Nachricht selbst wird nie übersetzt.
- **Gerätenamen** („Firefox auf Windows“ / „Firefox on Windows“) entstehen einmal bei der Anmeldung in der damaligen Sprache.
- **Neue Texte:** Jeder neue Text kommt in `apps/web/src/i18n/messages/` (Oberfläche) oder, bei Servermeldungen, in `ServerTexts.cs`. Beide Tests schlagen sonst an.
- **E2E-Tests** laufen weiter mit einem deutschen Browser (`locale: 'de-DE'`), dazu gibt es `e2e/language.spec.ts`.

## Bewusst nicht entschieden

- **Weitere Sprachen.** Das Paket kann sie aufnehmen (`Locale`-Typ erweitern, Texte ergänzen). Pluralregeln liefert `Intl.PluralRules`, bei mehr als zwei Formen müsste das Trennzeichen `|` durch eine Liste ersetzt werden.
- **Zeitzone aus der Sprache.** Die Zeitzone bleibt eine eigene Angabe im Profil.
- **Übersetzte Identity-Fehler.** Die Passwortregeln des Servers stehen vorerst in Englisch, wenn der Client sie nicht vorher selbst prüft (er tut es, mit eigenen Texten).
- **Übersetzte Protokolle und Konfigurationsfehler.** Sie richten sich an Entwickler und bleiben Deutsch.
