# ADR-002: Entscheidungen in Phase 1 und 2

Status: festgelegt (2026-11-25)

## Entscheidungen

| Thema | Entscheidung | Begründung |
|---|---|---|
| Paketmanager | npm Workspaces | pnpm war auf dem Entwicklungsrechner nicht installiert. npm reicht für Phase 1 bis 2. Ein späterer Wechsel auf pnpm ist ohne Codeänderung möglich. |
| Monorepo-Tooling | Keins (kein Nx/Turborepo) | Bei vier Paketen und einer App bringt es noch keinen Nutzen. Wird bei wachsender Paketzahl neu bewertet. |
| Web-Pakete als Quellcode | Pakete zeigen mit `main` auf `src/index.ts` | Kein eigener Build-Schritt je Paket. Vite und Vitest lösen die TypeScript-Quellen direkt auf. |
| Login-Kennung | E-Mail-Adresse | Einfachste Variante. Eindeutigkeit wird per Identity erzwungen. |
| E-Mail-Bestätigung, Passwort-Reset | Noch nicht umgesetzt | Brauchen einen Mailversand. Wird als eigener Schritt nach Phase 2 geplant. |
| `ApplicationUser` | Liegt in `Messenger.Infrastructure` | Hält `Messenger.Domain` frei von ASP.NET-Identity-Abhängigkeiten. Fachdaten stehen in `UserProfile`. |
| Auth- und Profil-Services | Schnittstellen und DTOs in `Application`, Implementierung in `Infrastructure` | Die Services brauchen `UserManager` und EF Core direkt. Eine zusätzliche Repository-Schicht wäre in Phase 2 unnötige Komplexität. |
| Zeitstempel | `DateTime` in UTC | SQLite kann `DateTimeOffset` nicht sortieren oder vergleichen. |
| Parallele Refreshes | 10 Sekunden Toleranz (`Jwt:RefreshReuseGraceSeconds`) | Zwei Tabs können gleichzeitig refreshen. Innerhalb des Fensters gilt Wiederverwendung nicht als Diebstahl. Die Anfrage wird abgelehnt, das Gerät aber nicht widerrufen. Der Client wiederholt einmal. |
| Access Token nach Widerruf | Bleibt bis zum Ablauf gültig (15 Minuten) | Folgt ADR-001, Regel 8. Eine Prüfung pro Request gegen die Datenbank wird bei Bedarf in Phase 9 neu bewertet. |
| Konto-Existenz bei Registrierung | Die API meldet „E-Mail bereits registriert“ | Bessere Bedienbarkeit. Die Registrierung ist per Rate Limiting geschützt. Bei Bedarf später durch E-Mail-Bestätigung ersetzbar. |
| Dev-Signierschlüssel | Steht in `appsettings.Development.json` | Nur für lokale Entwicklung. Produktion setzt `Jwt__SigningKey` per Umgebungsvariable. Die Anwendung startet ohne gültigen Schlüssel nicht. |

## Nicht getestet

- Die Docker-Dateien (`docker-compose.yml`, `docker/`) sind geschrieben, aber nicht ausgeführt, weil Docker auf dem Entwicklungsrechner nicht installiert ist.
