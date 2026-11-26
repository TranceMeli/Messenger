# Matching-Engine

Regelbasiertes Scoring ohne Machine Learning (Prompt 4.5). Die Engine liegt in `backend/Messenger.Domain/Matching/Engine` und kennt weder Datenbank noch Uhrzeit. Gleiche Eingabe ergibt immer dasselbe Ergebnis.

Zusammenhang mit anderen Entscheidungen: [ADR-003](../decisions/ADR-003-matching-kaltstart.md) (Kaltstart, Mindestgröße 4, Hintergrundjob).

## Anbindung: Matching-Lauf und Hintergrundjob

Die Engine selbst kennt keine Datenbank. `MatchingRunService` (Infrastructure) verbindet sie damit. `MatchingBackgroundService` ruft den Lauf alle `Matching:RunIntervalSeconds` Sekunden auf (Vorgabe 60, Entwicklung 15), der erste Lauf passiert direkt nach dem Start.

Ein Lauf in einer Transaktion:

1. **Pool laden:** Nutzer mit abgeschlossenem Onboarding, erlaubter Zuordnung, mindestens 3 Interessen und **ohne aktive Gruppe**. Wer länger wartet, kommt zuerst dran. Nutzer, die schon in einer Gruppe sind, werden nicht zusätzlich verteilt.
2. **Bestehende Gruppen füllen:** Jeder Wartende wird der am besten passenden aktiven Gruppe zugeordnet (`RankGroups`).
3. **Neue Gruppen bilden:** Aus dem Rest entstehen Gruppen (`ProposeGroups`). Name aus den zwei stärksten gemeinsamen Interessen („Zeichnen & Musik“), Themenfarbe aus Interessen und Kategorie. Wer am längsten gewartet hat, wird Admin, bis in Phase 4 Rollen vergeben werden.
4. **Dokumentieren:** Pro Zuordnung entstehen ein Ergebnis mit Score und Gründen, eine Zuordnung und ein Beitrittseintrag in der Historie.

Sicherheiten: Es läuft immer nur ein Lauf gleichzeitig (Sperre im Prozess), und der eindeutige Index auf aktive Mitgliedschaften verhindert doppelte Einträge. Ein zweiter Lauf ohne neue Nutzer ändert nichts. Fehler beenden den Job nicht, der nächste Lauf versucht es erneut. Bei mehreren API-Instanzen braucht der Job später eine verteilte Sperre.

Die Oberfläche fragt den Status ab (`GET /api/matching/me/status`) und zeigt „Wird gesucht“ samt „zuletzt geprüft“, bis die Zuordnung da ist. „Meine Gruppen“ (`GET /api/groups/mine`) liefert die Gründe als Code mit Details. Das Frontend macht daraus Sätze.

## Aufgaben

| Methode | Zweck |
|---|---|
| `Rate(candidate, group)` | Bewertet einen Nutzer gegen eine Gruppe (0 bis 1) und nennt die Gründe. Wendet keine Regeln an. |
| `Match(candidate, group)` | Wie `Rate`, aber mit Ausschlussregeln und Mindestwert. Liefert `null`, wenn keine Zuordnung erlaubt ist. |
| `RankGroups(candidate, groups)` | Alle zulässigen Gruppen für einen Nutzer, beste zuerst. |
| `Assess(group)` | Bewertet die ganze Gruppe: Zusammenhalt, Vielfalt, Größe. |
| `ProposeGroups(pool)` | Bildet aus wartenden Nutzern neue Gruppen. |

## Kriterien

Jedes Kriterium liefert einen Wert von 0 bis 1.

| Kriterium | Berechnung |
|---|---|
| Interessen | Anteil der Gruppe, der jedes Interesse des Nutzers teilt, addiert und geteilt durch `min(Anzahl Interessen, 5)`. Wer viele Interessen wählt, wird so nicht benachteiligt. |
| Ziele | Wie Interessen. Entfällt, wenn der Nutzer oder die Gruppe keine Ziele hat. |
| Aktivitätszeiten | Anteil der Wunschzeiten, die mindestens die Hälfte der Mitglieder mit Angabe ebenfalls nennt. Entfällt ohne Angabe. |
| Gruppengröße | Wunsch (klein, mittel, groß) gegen die Größenklasse der Gruppe: gleich 1, benachbart 0,5, sonst 0. |
| Intensität | Wunsch gegen die mittlere Intensität der Gruppe, gleiche Abstufung wie bei der Größe. |
| Vielfalt | Nur in den Modi „Ergänzend“ und „Entdeckung“, siehe unten. |

**Fehlende Angaben zählen nicht als 0.** Das Gewicht eines fehlenden Kriteriums verteilt sich auf die übrigen. Ein Nutzer ohne Ziele wird dadurch nicht bestraft.

## Modi und Gewichte

Maßgeblich ist der Modus des Nutzers. Die Gewichte stehen in `MatchingOptions.Weights` und sind konfigurierbar.

| Modus | Interessen | Ziele | Zeiten | Größe | Intensität | Vielfalt |
|---|---:|---:|---:|---:|---:|---:|
| Kombiniert (Vorgabe) | 0,45 | 0,30 | 0,10 | 0,10 | 0,05 | – |
| Nur Interessen | 0,70 | – | 0,10 | 0,15 | 0,05 | – |
| Nur Ziele | 0,10 | 0,65 | 0,10 | 0,10 | 0,05 | – |
| Ergänzend | 0,30 | 0,20 | 0,05 | 0,10 | 0,05 | 0,30 |
| Entdeckung | 0,30 | 0,20 | 0,05 | 0,10 | 0,10 | 0,25 |

**Vielfalt** braucht eine gemeinsame Basis (Interessen- oder Zielpassung von mindestens 0,15). Ohne sie ist der Wert 0, sonst wäre es Zufall statt Matching.

- **Ergänzend:** Anteil der Interessen des Nutzers, die in der Gruppe niemand hat. Was bringt er mit?
- **Entdeckung:** Anteil der Gruppeninteressen, die der Nutzer noch nicht hat. Was findet er dort Neues?

Die **Offenheit** des Nutzers skaliert nur das Gewicht der Vielfalt: niedrig ×0,5, mittel ×1, hoch ×1,5.

## Regeln für echte Zuordnungen (`Match`)

Eine Zuordnung findet nicht statt, wenn

- der Nutzer neue Zuordnungen pausiert hat,
- der Nutzer die Gruppe verlassen hat (nie erneut zuordnen, Prompt 2.5),
- der Nutzer weniger als 3 Interessen hat,
- der Nutzer schon Mitglied ist oder die Gruppe leer ist,
- die Gruppe bereits das 1,5-Fache ihres Größenrichtwerts erreicht hat,
- der Score unter 0,35 liegt.

## Gruppenbewertung (`Assess`)

| Wert | Bedeutung |
|---|---|
| Zusammenhalt | Mittel aus der Bewertung jedes Mitglieds gegen den Rest der Gruppe. |
| Vielfalt | Anteil der Themenbereiche (Kategorien) im Katalog, die die Gruppe abdeckt. |
| Größe | Wie nah die Mitgliederzahl am Richtwert liegt. |
| Gesamt | 0,70 Zusammenhalt, 0,15 Vielfalt, 0,15 Größe. |

Die Werte zeigen später auch, ob eine bestehende Gruppe nach Austritten weiterhin sinnvoll zusammengesetzt ist (Prompt 5.3).

## Gruppenbildung (`ProposeGroups`)

1. Die Eingabereihenfolge gilt als Wartezeit. Wer weiter vorn steht, wird zuerst berücksichtigt.
2. Nur zulässige Nutzer kommen in Frage (nicht pausiert, mindestens 3 Interessen). Doppelte zählen einmal.
3. Der erste Nutzer wird zum Kern. Reihum kommt jeweils der am besten passende dazu, bis die Zielgröße erreicht ist oder niemand mehr den Mindestscore schafft.
4. Die Gruppe entsteht ab 4 Mitgliedern und nur, wenn der Zusammenhalt mindestens 0,30 beträgt.
5. Findet ein Nutzer keine Gruppe, bleibt er im Pool und blockiert die Nutzer hinter sich nicht.

Zielgröße je Wunsch: klein 4, mittel 8, groß 15. Für die Gruppe gilt der gerundete Mittelwert ihrer Mitglieder, mindestens 4.

## Gründe

Das Ergebnis nennt Gründe als Code mit Details (`shared_interests`, `shared_goals`, `similar_activity_times`, `group_size_fit`, `complementary_interests`, `new_perspectives`). Das Frontend macht daraus deutsche Sätze. So lassen sich Texte ändern, ohne gespeicherte Ergebnisse anzufassen.

## Konfiguration

Alle Werte stehen in `MatchingOptions` mit den oben genannten Vorgaben: Mindestgröße, Mindestscore, Mindestzusammenhalt, Größenfaktor, Schwellen, Zielgrößen und Gewichte. Die Anbindung an die Konfigurationsdatei (`Matching:...`) folgt zusammen mit dem Hintergrundjob.

## Tests

`backend/Messenger.Tests/Matching` enthält 88 Testfälle (74 Testmethoden, einige mit mehreren Eingaben) mit Testprofilen aus dem echten Katalog: jedes Kriterium einzeln, alle Modi, Gründe, Ausschlussregeln, Gruppenbewertung und Gruppenbildung mit mehreren Interessen-Clustern, Außenseitern und pausierten Nutzern.

## Einstellungen ändern und Interessen vorschlagen

Siehe [ADR-006](../decisions/ADR-006-phase-3-nachtrag.md).

- **Änderungen wirken auf künftige Läufe.** Wer auf der Seite „Matching“ Interessen, Ziele oder Vorlieben ändert, bleibt in seinen Gruppen. Der nächste Lauf nutzt die neuen Angaben, wenn die Person wieder eine Gruppe sucht oder aufgefüllt wird.
- **Pause.** „Neue Zuordnungen erlauben“ aus nimmt die Person aus dem Pool, ohne Gruppen zu verlassen.
- **Vorgeschlagene Interessen haben kein Gewicht.** Solange ein Vorschlag `Pending` ist, kann ihn niemand auswählen, auch die vorschlagende Person nicht. Erst mit der Freigabe (drei verschiedene Vorschlagende) wird er ein normales Interesse, das jeder wählen kann.

