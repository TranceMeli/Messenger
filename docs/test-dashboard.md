# 🧪 Test-Dashboard – WeeOo

> **Lauf:** lokal (kein CI) · **Branch:** `main` · **Commit:** `98e3f74` plus ungesicherte Änderungen (Konten ohne Mailserver, neue Button- und Schalter-Optik) · **Umgebung:** Entwicklungsrechner, PostgreSQL · **Stand:** 2026-12-21

## 🚦 Release-Status: ✅ Freigabe für den lokalen Betrieb empfohlen

| Gesamt | ✅ Bestanden | ❌ Fehlgeschlagen | ⏭️ Übersprungen | ⚠️ Flaky | ⏱️ Dauer |
|:--:|:--:|:--:|:--:|:--:|:--:|
| 2264 | 2262 (100 % der gelaufenen) | 0 | 2 | 0 | 22 min 50 s (Summe der Ebenen) |

Die zwei übersprungenen E2E-Tests laufen nur auf Anfrage, weil sie Dateien schreiben (Screenshots und Abnahmelauf).

**Stand der Zahlen:** Vollauf am 2026-12-21 auf dem aktuellen Arbeitsstand, mit der neuen Optik von `WButton` und `WToggle`. Ein [Live-Dashboard](https://trancemeli.github.io/Messenger/) mit Übersicht und Detailseiten je Ebene (alle Tests durchsuchbar) wird bei jedem Push auf `main` neu erzeugt. Es wird mit `node scripts/test-dashboard.mjs <Ergebnisordner>` aus den Ergebnisdateien erzeugt.

**Trend:** Es gibt noch keine Historie, da kein CI läuft.

## 🔴 Aktuelle Fehler (zuerst handeln)

Keine offenen Fehler. 🎉

## 📊 Ergebnisse nach Ebene

| Ebene | Werkzeug | Tests | Pass-Rate | Status |
|---|---|--:|--:|:--:|
| Backend (Domäne, Dienste, API, Echtzeit) | xUnit gegen echtes PostgreSQL | 906 | 100 % | 🟢 |
| Web-App (Komponenten, Stores, Helfer) | Vitest, jsdom | 1240 | 100 % | 🟢 |
| Pakete (`ui`, `validation`, `api-client`, `signalr-client`, `i18n`) | Vitest | 70 | 100 % | 🟢 |
| Ende zu Ende (Browser, mehrere Sitzungen) | Playwright, Chromium | 48 | 100 % der gelaufenen (46 von 46) | 🟢 |
| Barrierefreiheit | axe (WCAG 2.1 A und AA) | 13 Ansichten in hell, dunkel und Handybreite, dazu Englisch und die Konto-Seiten | 0 Verstöße | 🟢 |
| Typen und Stil | `vue-tsc`, `tsc`, ESLint, Prettier | alle Workspaces | keine Fehler | 🟢 |

## 🧱 Backend nach Bereich

Die Tabelle zählt Testmethoden. Theorien mit mehreren Eingaben laufen als einzelne Fälle, daher liegt die Summe unter 906.

| Bereich | Testmethoden | Status |
|---|--:|:--:|
| Chat und Nachrichten | 203 | 🟢 |
| Matching | 174 | 🟢 |
| Gruppen und Sicherheit | 130 | 🟢 |
| Medien | 54 | 🟢 |
| Echtzeit (SignalR) | 39 | 🟢 |
| Anmeldung und Profil | 33 | 🟢 |
| Konten ohne Mailserver | 23 | 🟢 |
| Push-Benachrichtigungen | 22 | 🟢 |
| Suche | 17 | 🟢 |
| App-Moderationsteam | 14 | 🟢 |
| Sonstiges | 11 | 🟢 |
| Sprachumschaltung | 10 | 🟢 |
| Privatsphäre-Einstellungen | 10 | 🟢 |

## ⚠️ Flaky Tests

Im ersten Vollauf des Tages scheiterten zwei Dinge, beide ohne Fehler im Produktcode:

- `00-phase4-ablauf` brauchte 25 bis 28 s bei 30 s Standardzeit und riss durch zurückgebliebene Konten im Matching-Pool mehrere Folgetests mit. Das Zeitlimit des Tests ist jetzt 90 s. Mit und ohne die neue Button-Optik dauert er gleich lang (26,3 s gegenüber 25,1 s).
- `settings` verfehlte einmal die Zeit beim Warten auf eine Echtzeit-Nachricht. Einzeln lief er dreimal in Folge grün, auch im nächsten Vollauf.

Der letzte Vollauf ist ohne Fehler und ohne Wiederholung durchgelaufen. Beobachten: `settings`.

## ⚠️ Lücken

- Kein CI: Die Läufe sind lokal und nicht automatisiert.
- Das Ablaufen der Links (Bestätigung 24 h, Zurücksetzen 60 min) wird nur als Einstellung geprüft, nicht über die echte Zeit.
- Der Schalter (`WToggle`) ist nur nach der Anmeldung sichtbar und wurde per Hand noch nicht angesehen.

## 🔗 Schnellzugriff

- [Live-Dashboard auf GitHub Pages](https://trancemeli.github.io/Messenger/)
- [Testübersicht (Englisch)](../tests.md)
- [Abnahmebericht Phase 6](abnahme-phase-6.md)
- [Konten ohne Mailserver (ADR-010)](decisions/ADR-010-konten-ohne-mailserver-und-app-moderation.md)

<details>
<summary>ℹ️ Details zur Testumgebung</summary>

- Browser: Chromium (Playwright)
- OS: Windows 11 · Node 22 · .NET 10
- Datenbank: PostgreSQL, pro Test eine Kopie einer migrierten Vorlage
- Testdaten: Seed aus `appsettings.Development.json`, E2E mit frischer Datenbank je Lauf

</details>
