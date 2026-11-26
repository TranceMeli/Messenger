# ADR-001: Token-Speicherung und Sitzungsverwaltung

Status: festgelegt (2026-11-25)

## Kontext

WeeOo läuft als Web-App, Desktop-App (Tauri 2) und Mobile-App (Capacitor). Authentifiziert wird mit ASP.NET Core Identity, JWT Access Tokens und rotierenden Refresh Tokens. Der Master-Prompt verlangt einen „sicheren Token-Speicher je Plattform", legt aber nicht fest, wo die Tokens liegen.

## Entscheidung

| Plattform | Access Token | Refresh Token |
|---|---|---|
| Web | nur im Arbeitsspeicher (Pinia), nie in localStorage oder sessionStorage | HttpOnly-Cookie: `Secure`, `SameSite=Strict` (oder `Lax`, falls Cross-Site-Flows nötig werden), `Path=/api/auth` |
| Desktop (Tauri) | nur im Arbeitsspeicher | OS-Keychain (Windows Credential Manager, macOS Keychain, Linux Secret Service) über ein Tauri-Plugin; Übertragung im Request-Body |
| Mobile (Capacitor) | nur im Arbeitsspeicher | Keychain (iOS) bzw. Keystore (Android) über ein Secure-Storage-Plugin; Übertragung im Request-Body |

Die Plattform-Unterschiede sind hinter einem Interface im Paket `secure-storage` bzw. `platform` gekapselt. Geschäftslogik und UI kennen den Speicherort nicht.

## Regeln

1. **Access Token** ist kurzlebig (Richtwert 15 Minuten, konfigurierbar) und wird nur im Authorization-Header gesendet.
2. **Refresh Token** ist pro Gerät (`Device`) gespeichert, rotiert bei jeder Nutzung und wird serverseitig nur als Hash abgelegt. Richtwert für die Laufzeit: 30 Tage, konfigurierbar.
3. **Wiederverwendung erkennen:** Wird ein bereits rotierter Refresh Token erneut verwendet, wird die gesamte Token-Familie dieses Geräts widerrufen.
4. **Zwei Transportwege am Refresh-Endpunkt:** Cookie (Web) und Request-Body (native Apps). Das Backend erkennt den Weg am Client-Typ, den die App beim Login mitsendet, und lässt den Cookie-Weg nur für Web-Clients zu.
5. **CSRF-Schutz** für den Cookie-Weg: SameSite, Origin-Prüfung und ein Custom-Header am Refresh- und Logout-Endpunkt.
6. **CORS:** Nur explizit erlaubte Origins, `AllowCredentials` nur für die Web-Origin. Tauri- und Capacitor-Origins werden separat erlaubt und senden keine Cookies.
7. **SignalR:** Die Verbindung wird mit dem Access Token aufgebaut (`accessTokenFactory`, Token als Query-Parameter `access_token` nur für den WebSocket-Handshake). Query-Strings mit Tokens werden nicht geloggt. Läuft der Token ab, wird die Verbindung nach dem Refresh neu aufgebaut.
8. **Logout und Gerätewiderruf** invalidieren den Refresh Token serverseitig sofort. Der Access Token läuft von selbst ab.
9. **Logs:** Keine Tokens, Cookies oder Authorization-Header in Logs.

## Folgen

- Seitenreload im Web: Die App holt per Refresh-Cookie einen neuen Access Token, bevor sie Daten lädt.
- Zwei Auth-Wege erhöhen den Testaufwand. Beide brauchen Integrationstests, inklusive Wiederverwendungs-Erkennung und CSRF.
- Werden Web-API und Web-App auf getrennten Domains betrieben, müssen Cookie-Domain und `SameSite` neu bewertet werden.

## Offen

- Genaue Laufzeiten (Access und Refresh) sind Startwerte und werden in der Auth-Phase bestätigt.
- Auswahl der konkreten Secure-Storage-Plugins für Tauri und Capacitor, vor Phase 7 und 8 zu prüfen (Kompatibilität mit den dann aktuellen Versionen).
