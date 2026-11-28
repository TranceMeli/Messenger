# UML-Diagramme (Stand: Phase 1 bis 5)

Die Diagramme sind in Mermaid geschrieben und werden von GitHub, VS Code (Markdown-Vorschau mit Mermaid-Erweiterung) und vielen Markdown-Viewern direkt gerendert.
Sie bilden den **tatsächlichen Code-Stand** ab. Die Abschnitte 1 bis 11 zeigen den Stand von Phase 1 und 2, die späteren Phasen ergänzen sie ab Abschnitt 12.

## 1. Systemüberblick

```mermaid
flowchart LR
    subgraph Browser
        WEB["apps/web<br/>Vue 3 · Pinia · Router"]
    end

    subgraph Pakete["packages/ (geteilt)"]
        UI["ui<br/>Tokens, Komponenten"]
        APIC["api-client<br/>Axios, Token-Refresh"]
        MOD["models<br/>TypeScript-Typen"]
        VAL["validation<br/>Regeln"]
    end

    subgraph Backend["backend/ (.NET 10)"]
        API["Messenger.Api<br/>Controller, Middleware"]
        APP["Messenger.Application<br/>DTOs, Interfaces, Validatoren"]
        DOM["Messenger.Domain<br/>Entitäten"]
        INF["Messenger.Infrastructure<br/>Identity, EF Core, JWT"]
    end

    DB[("PostgreSQL<br/>weeoo")]

    WEB --> UI
    WEB --> APIC
    WEB --> VAL
    APIC --> MOD
    WEB -- "HTTP /api (Vite-Proxy / nginx)" --> API
    API --> APP
    API --> INF
    INF --> APP
    APP --> DOM
    INF --> DOM
    INF --> DB
```

## 2. Backend-Schichten und Abhängigkeiten

Abhängigkeiten zeigen immer nach innen. `Domain` kennt nichts anderes.

```mermaid
flowchart TB
    API["Messenger.Api<br/>AuthController · ProfileController · DevicesController · SystemController<br/>ValidationFilter · CsrfProtection · GlobalExceptionHandler"]
    INF["Messenger.Infrastructure<br/>AuthService · DeviceService · ProfileService<br/>TokenService · AppDbContext · DevelopmentSeeder"]
    APP["Messenger.Application<br/>Auth/Dtos · Auth/Validators · IAuthService · IDeviceService<br/>Profiles/Dtos · Profiles/Validators · IProfileService<br/>Common: Result · Error"]
    DOM["Messenger.Domain<br/>UserProfile · Device · RefreshToken"]

    API --> APP
    API --> INF
    INF --> APP
    APP --> DOM
    INF --> DOM
```

## 3. Klassendiagramm: Domain

`ApplicationUser` liegt in der Infrastruktur (Identity), damit die Domain frei von Identity-Abhängigkeiten bleibt.

```mermaid
classDiagram
    class ApplicationUser {
        <<Infrastructure, IdentityUser~Guid~>>
        +Guid Id
        +string Email
        +string PasswordHash
        +DateTime CreatedAt
    }

    class UserProfile {
        +Guid UserId
        +string DisplayName
        +string? Bio
        +string? AvatarUrl
        +string Language
        +string TimeZone
        +bool ShowBio
        +bool ShowLanguageAndTimeZone
        +bool ShowLastSeen
        +DateTime CreatedAt
        +DateTime UpdatedAt
    }

    class Device {
        +Guid Id
        +Guid UserId
        +DevicePlatform Platform
        +string DeviceIdentifier
        +string Name
        +string? PushToken
        +string? PublicKey
        +DateTime CreatedAt
        +DateTime LastSeenAt
        +DateTime? RevokedAt
        +bool IsRevoked
        +bool UsesCookieTransport
    }

    class RefreshToken {
        +Guid Id
        +Guid UserId
        +Guid DeviceId
        +string TokenHash
        +DateTime CreatedAt
        +DateTime ExpiresAt
        +DateTime? UsedAt
        +DateTime? RevokedAt
        +Guid? ReplacedByTokenId
        +IsExpired(utcNow) bool
    }

    class DevicePlatform {
        <<enumeration>>
        Web
        Desktop
        Android
        Ios
    }

    ApplicationUser "1" -- "1" UserProfile : hat
    ApplicationUser "1" -- "0..*" Device : meldet an
    Device "1" -- "0..*" RefreshToken : besitzt
    Device --> DevicePlatform
```

## 4. Klassendiagramm: Application und Infrastructure

```mermaid
classDiagram
    class IAuthService {
        <<interface>>
        +RegisterAsync(RegisterRequest) Result~AuthResult~
        +LoginAsync(LoginRequest) Result~AuthResult~
        +RefreshAsync(token, viaCookie) Result~AuthResult~
        +LogoutAsync(token) Result
    }
    class IDeviceService {
        <<interface>>
        +ListAsync(userId, currentDeviceId) DeviceDto[]
        +RevokeAsync(userId, deviceId) Result
        +RevokeOthersAsync(userId, currentDeviceId) Result~int~
    }
    class IProfileService {
        <<interface>>
        +GetAsync(userId) Result~ProfileDto~
        +UpdateAsync(userId, UpdateProfileRequest) Result~ProfileDto~
    }
    class ITokenService {
        <<interface>>
        +CreateAccessToken(userId, email, deviceId)
        +CreateRefreshToken() token, hash
        +HashRefreshToken(token) string
    }

    class AuthService
    class DeviceService
    class ProfileService
    class TokenService
    class AppDbContext
    class DevelopmentSeeder

    class Result~T~ {
        +bool IsSuccess
        +Error? Error
        +T Value
    }
    class Error {
        +ErrorCode Code
        +string Message
        +Details
    }

    IAuthService <|.. AuthService
    IDeviceService <|.. DeviceService
    IProfileService <|.. ProfileService
    ITokenService <|.. TokenService

    AuthService --> AppDbContext
    AuthService --> ITokenService
    DeviceService --> AppDbContext
    ProfileService --> AppDbContext
    DevelopmentSeeder --> AppDbContext

    IAuthService ..> Result~T~
    Result~T~ --> Error

    class AuthController
    class ProfileController
    class DevicesController
    AuthController --> IAuthService
    ProfileController --> IProfileService
    DevicesController --> IDeviceService
```

## 5. DTOs

```mermaid
classDiagram
    class RegisterRequest {
        +string Email
        +string Password
        +string DisplayName
        +DevicePlatform Platform
        +string DeviceIdentifier
        +string? DeviceName
    }
    class LoginRequest {
        +string Email
        +string Password
        +DevicePlatform Platform
        +string DeviceIdentifier
        +string? DeviceName
    }
    class RefreshRequest {
        +string? RefreshToken
    }
    class AuthResponse {
        +string AccessToken
        +int ExpiresIn
        +UserDto User
        +Guid DeviceId
        +string? RefreshToken
    }
    class UserDto {
        +Guid Id
        +string Email
        +string DisplayName
    }
    class DeviceDto {
        +Guid Id
        +string Platform
        +string Name
        +DateTime CreatedAt
        +DateTime LastSeenAt
        +bool IsCurrent
    }
    class ProfileDto
    class UpdateProfileRequest

    AuthResponse --> UserDto
```

## 6. Datenbank (ER-Diagramm)

```mermaid
erDiagram
    AspNetUsers ||--|| UserProfiles : "UserId"
    AspNetUsers ||--o{ Devices : "UserId"
    AspNetUsers ||--o{ RefreshTokens : "UserId"
    Devices ||--o{ RefreshTokens : "DeviceId"

    AspNetUsers {
        guid Id PK
        string Email UK
        string PasswordHash
        int AccessFailedCount
        datetime LockoutEnd
        datetime CreatedAt
    }
    UserProfiles {
        guid UserId PK, FK
        string DisplayName
        string Bio
        string AvatarUrl
        string Language
        string TimeZone
        bool ShowBio
        bool ShowLanguageAndTimeZone
        bool ShowLastSeen
        datetime CreatedAt
        datetime UpdatedAt
    }
    Devices {
        guid Id PK
        guid UserId FK
        string Platform
        string DeviceIdentifier
        string Name
        string PushToken
        string PublicKey
        datetime CreatedAt
        datetime LastSeenAt
        datetime RevokedAt
    }
    RefreshTokens {
        guid Id PK
        guid UserId FK
        guid DeviceId FK
        string TokenHash UK
        datetime CreatedAt
        datetime ExpiresAt
        datetime UsedAt
        datetime RevokedAt
        guid ReplacedByTokenId
    }
```

Die Identity-Standardtabellen (Rollen, Claims, Logins, Tokens) sind angelegt, werden aber noch nicht genutzt und hier weggelassen.

## 7. Sequenz: Login im Web

```mermaid
sequenceDiagram
    actor U as Nutzer
    participant V as LoginView
    participant S as Auth-Store (Pinia)
    participant A as API (AuthController)
    participant AS as AuthService
    participant DB as PostgreSQL

    U->>V: E-Mail und Passwort absenden
    V->>V: Client-Validierung (validation)
    V->>S: login(email, password)
    S->>A: POST /api/auth/login (platform=Web, deviceIdentifier)
    A->>A: ValidationFilter (FluentValidation)
    A->>AS: LoginAsync
    AS->>DB: Nutzer suchen, Passwort und Sperre prüfen
    AS->>DB: Gerät finden oder anlegen, alte Tokens widerrufen
    AS->>DB: neuen RefreshToken (Hash) speichern
    AS-->>A: AuthResult
    A-->>S: 200 AuthResponse (ohne RefreshToken)<br/>Set-Cookie weeoo_rt (HttpOnly, SameSite=Strict, Path /api/auth)
    S->>S: accessToken nur im Speicher halten
    S-->>V: angemeldet
    V->>U: Weiterleitung zur Startseite
```

## 8. Sequenz: Sitzung nach Reload oder abgelaufenem Access Token

```mermaid
sequenceDiagram
    participant R as Router-Guard / API-Client
    participant A as API (AuthController)
    participant CSRF as CsrfProtection
    participant AS as AuthService
    participant DB as PostgreSQL

    R->>A: POST /api/auth/refresh<br/>Cookie weeoo_rt + Header X-WeeOo-Csrf
    A->>CSRF: Header und Origin prüfen
    CSRF-->>A: ok
    A->>AS: RefreshAsync(token, viaCookie=true)
    AS->>DB: Token per Hash suchen
    AS->>AS: Gerät nicht widerrufen? Transportweg passt? Nicht abgelaufen? Noch nicht benutzt?
    AS->>DB: alten Token als benutzt markieren
    AS->>DB: neuen RefreshToken speichern (Rotation)
    AS-->>A: AuthResult
    A-->>R: 200 neuer AccessToken + neuer Cookie
    Note over R: Scheitert der Refresh, endet die Sitzung<br/>und der Nutzer wird zur Anmeldung geleitet.
```

## 9. Sequenz: Wiederverwendung eines alten Refresh Tokens

```mermaid
sequenceDiagram
    participant X as Angreifer oder zweiter Tab
    participant AS as AuthService
    participant DB as PostgreSQL

    X->>AS: RefreshAsync(bereits rotierter Token)
    AS->>DB: Token laden (UsedAt gesetzt)
    alt innerhalb von 10 Sekunden (Parallelanfrage)
        AS-->>X: 401, Gerät bleibt gültig
        Note over X: Der Client wiederholt einmal mit dem<br/>inzwischen neuen Cookie.
    else später (Verdacht auf Diebstahl)
        AS->>DB: Gerät widerrufen (RevokedAt)
        AS->>DB: alle Tokens des Geräts widerrufen
        AS-->>X: 401
    end
```

## 10. Zustände

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Aktiv: Login oder Registrierung
    Aktiv --> Benutzt: Refresh (Rotation)
    Aktiv --> Widerrufen: Logout, Geräte abmelden, Login auf demselben Gerät
    Aktiv --> Abgelaufen: nach 30 Tagen
    Benutzt --> Widerrufen: Wiederverwendung nach dem Zeitfenster
    Benutzt --> [*]
    Widerrufen --> [*]
    Abgelaufen --> [*]
```

Das Diagramm zeigt den Lebenszyklus eines **RefreshToken**. Ein **Device** ist aktiv, bis `RevokedAt` gesetzt wird. Dann sind auch alle seine Tokens widerrufen.

## 11. Frontend-Struktur (apps/web)

```mermaid
flowchart TB
    MAIN["main.ts"] --> APPV["App.vue<br/>Header, Navigation"]
    MAIN --> RT["router/index.ts<br/>Guards: requiresAuth, guestOnly"]
    RT --> V1["LoginView"]
    RT --> V2["RegisterView"]
    RT --> V3["HomeView"]
    RT --> V4["ProfileView"]
    RT --> V5["DevicesView"]

    V1 & V2 --> AUTH["stores/auth.ts<br/>accessToken nur im Speicher"]
    V4 & V5 --> SVC["services/api.ts"]
    AUTH --> SVC
    APPV --> THEME["stores/theme.ts"]
    SVC --> CLIENT["packages/api-client<br/>Interceptor: Bearer, 401 → Refresh, Retry"]
    V1 & V2 & V4 --> VALID["packages/validation"]
    V1 & V2 & V3 & V4 & V5 --> UIPKG["packages/ui<br/>WButton, WInput, WCard ..."]
```

## 12. Datenmodell Phase 3 (Matching und Gruppen, Schritt 1)

Nur das Datenmodell und die Kataloge sind umgesetzt. Matching-Engine, Hintergrundjob und die Endpunkte zum Speichern von Nutzerangaben folgen in den nächsten Schritten.

```mermaid
erDiagram
    AspNetUsers ||--o{ UserInterests : "wählt"
    AspNetUsers ||--o{ UserGoals : "wählt"
    AspNetUsers ||--o| MatchingPreferences : "hat"
    AspNetUsers ||--o{ GroupMembers : "Mitglied"
    AspNetUsers ||--o{ GroupJoinHistory : "Beitritte/Austritte"
    AspNetUsers ||--o{ MatchingResults : "bewertet"
    AspNetUsers ||--o{ GroupAssignments : "zugeordnet"

    InterestCategories ||--o{ Interests : "enthält"
    Interests ||--o{ UserInterests : ""
    Interests ||--o{ InterestSuggestions : "Vorschläge"
    AspNetUsers ||--o{ InterestSuggestions : "schlägt vor"
    Interests ||--o{ GroupInterests : "prägt"
    ConversationGoals ||--o{ UserGoals : ""

    Groups ||--o{ GroupInterests : ""
    Groups ||--o{ GroupMembers : ""
    Groups ||--o{ GroupJoinHistory : ""
    Groups ||--o{ MatchingResults : ""
    Groups ||--o{ GroupAssignments : ""
    MatchingResults ||--o{ GroupAssignments : "begründet"

    InterestCategories {
        int Id PK
        string Key UK
        string Name
        int SortOrder
    }
    Interests {
        int Id PK
        int CategoryId FK
        string Key UK
        string Name
        string Status "Approved, Pending, Rejected"
        guid SuggestedByUserId FK
    }
    InterestSuggestions {
        int InterestId PK
        guid UserId PK
        datetime CreatedAt "ab 3 verschiedenen: Interesse freigegeben (ADR-006)"
    }
    ConversationGoals {
        int Id PK
        string Key UK
        string Name
        string Description
    }
    MatchingPreferences {
        guid UserId PK
        string Mode
        string GroupSize
        string Openness
        string Intensity
        int ActivityTimes "Flags"
        bool AllowAssignments
        datetime OnboardingCompletedAt "null = Onboarding offen"
    }
    Groups {
        guid Id PK
        string Name
        string Topic
        string Mode
        int TargetSize
        string Status "Active, Inactive, Archived"
        datetime LastActivityAt
    }
    GroupMembers {
        guid Id PK
        guid GroupId FK
        guid UserId FK
        string Role "Member, Moderator, Admin"
        string Status "Active, Left, Removed"
        bool IsMuted
        datetime JoinedAt
        datetime LeftAt
    }
    MatchingResults {
        guid Id PK
        guid UserId FK
        guid GroupId FK
        double Score
        json Reasons "Code + Details"
    }
    GroupAssignments {
        guid Id PK
        guid UserId FK
        guid GroupId FK
        guid MatchingResultId FK
    }
    GroupJoinHistory {
        guid Id PK
        guid UserId FK
        guid GroupId FK
        string Event "Joined, Left, Removed"
    }
```

Wichtige Regeln im Datenmodell:

- **Eine aktive Mitgliedschaft pro Gruppe und Nutzer.** Das erzwingt ein partieller eindeutiger Index auf `GroupMembers (GroupId, UserId) WHERE Status = 'Active'`. Beendete Mitgliedschaften bleiben als Historie.
- **Kataloge sind Seed-Daten der Migration** (3 Kategorien, 15 Interessen, 8 Ziele) mit festen IDs und Schlüsseln.
- **Katalogeinträge sind durch Fremdschlüssel geschützt.** Ein Interesse, das Nutzer gewählt haben, lässt sich nicht löschen.
- **Gründe einer Zuordnung** werden als Code mit Details gespeichert, nicht als fertiger Satz.

## 13. Datenmodell Phase 4 (Sicherheit und Moderation)

Ergänzt Abschnitt 12 um Blockaden, Meldungen und das Moderationsprotokoll. Die Gruppen- und Mitgliedertabellen sind dort beschrieben.

```mermaid
erDiagram
    AspNetUsers ||--o{ UserBlocks : "blockiert"
    AspNetUsers ||--o{ UserReports : "meldet / wird gemeldet"
    Groups ||--o{ UserReports : "Ort der Meldung"
    UserReports ||--o{ ModerationActions : "entschieden durch"
    Groups ||--o{ ModerationActions : ""
    AspNetUsers ||--o{ ModerationActions : "entscheidet / betroffen"

    UserBlocks {
        guid Id PK
        guid BlockerId FK
        guid BlockedUserId FK
        datetime CreatedAt
    }
    UserReports {
        guid Id PK
        guid ReporterId FK
        guid ReportedUserId FK
        guid GroupId FK
        string Reason "Spam, Harassment, HateSpeech, InappropriateContent, Other"
        string Details "optional, höchstens 500 Zeichen"
        string Status "Open, Reviewed, Closed"
        datetime CreatedAt
    }
    ModerationActions {
        guid Id PK
        guid ReportId FK
        guid GroupId FK
        guid ModeratorId FK
        guid TargetUserId FK
        string Type "Warning, Removal, Dismissal"
        string InternalNote "nur für die Moderation"
        datetime CreatedAt
        datetime AcknowledgedAt "Hinweis gelesen"
    }
```

Regeln: `UserBlocks` ist pro Paar eindeutig. `UserReports` erlaubt pro Melder, gemeldeter Person und Gruppe nur eine offene Meldung (partieller Index auf `Status = 'Open'`). Jede Entscheidung bleibt in `ModerationActions` als Protokoll erhalten.

## 14. Rechte in Gruppen

```mermaid
flowchart LR
    M["Mitglied<br/>ansehen, verlassen, stummschalten, melden"] --> MOD["Moderator<br/>+ Meldungen sehen und entscheiden,<br/>Mitglieder verwarnen oder entfernen"]
    MOD --> A["Admin<br/>+ Gruppeninfo ändern, Rollen vergeben"]
```

Verwarnen, Entfernen und Rollenvergabe gehen nur gegen eine niedrigere Rolle. Die Matrix liegt in `GroupPermissions` (Domain), geprüft wird ausschließlich im `IGroupAuthorizer`.

## 15. Sequenz: Melden, Entscheiden, Hinweis

```mermaid
sequenceDiagram
    actor R as Meldende Person
    actor M as Moderator oder Admin
    actor T as Gemeldete Person
    participant API as API
    participant DB as Datenbank

    R->>API: POST /groups/{id}/members/{userId}/report
    API->>API: Recht ReportMember, Ziel aktiv in der Gruppe, Limit pro Nutzer
    API->>DB: UserReport (Open), eindeutig pro Fall
    API-->>R: 204 (409 bei offener Meldung)

    M->>API: GET /groups/{id}/reports
    API-->>M: Meldungen mit Melder, Text und canAct
    M->>API: POST /groups/{id}/reports/{rid}/decision (Warn, Remove, Dismiss)
    API->>API: Rolle höher als Ziel, nicht Melder, nicht Gemeldeter
    API->>DB: ModerationAction, Report Closed, bei Remove Mitglied Removed + Historie
    API-->>M: 204

    T->>API: GET /notices
    API-->>T: Art der Entscheidung und Gruppe (ohne Melder, Text, Notiz)
    T->>API: POST /notices/{id}/acknowledge
```

## 16. Sequenz: Austritt mit Nachfolge

```mermaid
sequenceDiagram
    actor U as Mitglied
    participant API as API
    participant Gate as Sperre (Matching und Gruppenänderungen)
    participant DB as Datenbank

    U->>API: POST /groups/{id}/leave
    API->>Gate: warten
    API->>DB: Mitgliedschaft Left, Historie Left
    alt war Admin und es bleiben Mitglieder
        API->>DB: Moderator, sonst dienstältestes Mitglied wird Admin
    else letztes Mitglied
        API->>DB: Gruppe Archived
    end
    API->>Gate: frei
    API-->>U: 204
    Note over API,DB: Der nächste Matching-Lauf füllt Gruppen unter 3 Mitgliedern zuerst auf und ordnet Ausgetretene nie wieder zu.
```

## 17. Datenmodell Phase 5 (Chat)

Ergänzt Abschnitt 12 (Gruppen) und 13 (Meldungen) um Unterhaltungen und Nachrichten.

```mermaid
erDiagram
    Groups ||--o| Conversations : "Gruppenchat (genau einer)"
    AspNetUsers ||--o{ Conversations : "privat: UserA, UserB, Eröffner"
    Conversations ||--o{ ConversationMembers : "Zeiger je Nutzer"
    Conversations ||--o{ Messages : ""
    AspNetUsers ||--o{ Messages : "sendet"
    Messages ||--o{ UserReports : "gemeldet (Kopie des Textes)"

    Conversations {
        guid Id PK
        string Type "Group, Direct"
        guid GroupId FK "nur Gruppenchat, eindeutig"
        guid UserAId FK "nur privat, kleinere ID"
        guid UserBId FK "nur privat, größere ID"
        guid InitiatorId FK "wer eröffnet hat"
        long LastSeq "Nummer der letzten Nachricht"
        datetime LastMessageAt
    }
    ConversationMembers {
        guid Id PK
        guid ConversationId FK
        guid UserId FK
        long LastDeliveredSeq "zugestellt bis"
        long LastReadSeq "gelesen bis (eigener Ungelesen-Zähler)"
        long LastReadSharedSeq "gelesen bis, soweit andere es sehen"
        bool IsMuted "nur privat"
        bool IsArchived "persönlich, Archiv des Nutzers"
        datetime PinnedAt "persönlich, null = nicht angeheftet"
    }
    Messages {
        guid Id PK
        guid ConversationId FK
        guid SenderId FK
        long Seq "lückenlos je Unterhaltung"
        guid ClientMessageId "eindeutig je Absender"
        string Body "höchstens 4000 Zeichen, bei Gelöschten leer"
        datetime CreatedAt
        datetime EditedAt "null = nie bearbeitet"
        datetime DeletedAt "null = nicht gelöscht"
        guid DeletedById "Absender oder Moderator"
        guid ReplyToMessageId "Antwort auf eine Nachricht derselben Unterhaltung"
    }
    MessageAttachments {
        guid Id PK
        guid MessageId FK "höchstens ein Anhang je Nachricht"
        string FileName "bereinigt"
        string ContentType "aus dem Inhalt erkannt"
        string Kind "Image, File"
        long SizeBytes
        int Width
        int Height
        string StorageKey "vom Server erzeugt"
        string ThumbnailKey
    }
    MessageReactions {
        guid MessageId PK
        guid UserId PK
        string Emoji PK "feste Auswahl, sechs Emojis"
        datetime CreatedAt
    }
    UserReports {
        guid MessageId "optional"
        string MessageText "Kopie zum Meldezeitpunkt"
        string MessageSource "Group, Direct"
    }
```

Die Datenbank erzwingt: Prüfregel `CK_Conversations_Shape` (entweder Gruppenchat oder zwei verschiedene, sortierte Personen), pro Gruppe ein Chat, pro Paar eine Unterhaltung, `Seq` eindeutig je Unterhaltung und `ClientMessageId` eindeutig je Absender. Gruppenchats haben keine eigene Mitgliederliste: Zugriff folgt aus `GroupMembers`.

## 18. Sequenz: Nachricht senden mit Echtzeit

```mermaid
sequenceDiagram
    actor A as Absender
    actor B as Empfänger
    participant API as API (REST)
    participant DB as Datenbank
    participant Hub as ChatHub (SignalR)

    A->>A: Nachricht sofort als „Wird gesendet“ anzeigen
    A->>API: POST /conversations/{id}/messages (clientMessageId, body)
    API->>API: Schreibrecht prüfen (Gruppe aktiv, nicht blockiert, Rate Limit)
    API->>DB: nächste Seq vergeben, Nachricht speichern, Gruppenaktivität setzen
    API-->>A: 201 mit gespeicherter Nachricht (bei Wiederholung 200, keine zweite)
    API->>Hub: MessageCreated an aktive Mitglieder (neu aus der Datenbank bestimmt)
    Hub-->>B: MessageCreated (neutral, ohne persönliche Angaben)
    B->>Hub: MarkDelivered(conversationId, seq)
    Hub->>DB: Zustellzeiger erhöhen (max alt, neu)
    Hub-->>A: StatusChanged (nur an Absender der betroffenen Nachrichten)
    B->>API: POST /conversations/{id}/read (sobald sichtbar und unten)
    API-->>A: StatusChanged über den Hub
```

## 19. Zustände einer eigenen Nachricht

```mermaid
stateDiagram-v2
    [*] --> Wird_gesendet: Client zeigt sofort an
    Wird_gesendet --> Nicht_gesendet: Netz- oder Serverfehler
    Nicht_gesendet --> Wird_gesendet: Erneut senden (gleiche clientMessageId)
    Nicht_gesendet --> [*]: Verwerfen
    Wird_gesendet --> Gesendet: Server hat gespeichert
    Gesendet --> Zugestellt: alle Empfänger haben sie erhalten
    Zugestellt --> Gelesen: alle Empfänger haben sie gelesen
```

Der Status folgt dem langsamsten Empfänger. Wer den Absender blockiert hat, zählt nicht als Empfänger.

## 20. Sequenz: Verbindungsabbruch und Nachladen

```mermaid
sequenceDiagram
    participant C as Client (Chat-Store)
    participant Hub as ChatHub
    participant API as API (REST)

    Hub--xC: Verbindung bricht ab (oder Token läuft ab)
    C->>C: Zustand „Keine Verbindung“, Banner, Senden bleibt möglich (wartet)
    C->>Hub: automatisch neu verbinden, Token frisch gelesen
    Hub-->>C: verbunden
    C->>API: GET /conversations (Liste neu)
    C->>API: GET /conversations/{id}/messages?afterSeq=n (offener Chat)
    API-->>C: alles, was fehlt, aufsteigend
    C->>C: zusammenführen ohne Dubletten, Status neu laden
```

Der Hub ist nicht die Datenquelle. Deshalb ist ein verpasstes Ereignis nie ein verlorenes: Die Nummer `Seq` zeigt eine Lücke, und `afterSeq` füllt sie.

## 21. Frontend-Struktur des Chats

```mermaid
flowchart TD
    subgraph apps/web
        CV[ChatsView<br/>/chats und /chat/id] --> CL[ChatList<br/>Filter, Zähler, Zustände]
        CV --> CP[ChatPane<br/>Kopf, Zustände, Schreibschutz]
        CV --> IP[ChatInfoPanel<br/>ab 1200 px]
        CP --> ML[MessageList<br/>Live-Region, Trenner, Nach unten]
        CP --> CO[Composer<br/>Enter sendet, Entwürfe]
        ML --> MB[MessageBubble<br/>Status, blockiert eingeklappt]
        MB --> MM[MessageMenu<br/>Kopieren, Melden]
        ML --> LB[LocalBubble<br/>Wird gesendet, Erneut senden]
        CP --> RD[ReceiptsDialog / ReportDialog]
        CL --> ST[(Chat-Store)]
        CP --> ST
    end
    ST --> AC[packages/api-client<br/>REST]
    ST --> SC[packages/signalr-client<br/>Hub-Verbindung]
    AC --> API[(API)]
    SC --> API
```

Der Store hält Liste, Verläufe, ausstehende Nachrichten und die Verbindung. Er verwirft beim Abmelden alles (Liste, Verläufe, Entwürfe, Verbindung).

## 22. Gesamtüberblick der Phasen

```mermaid
flowchart LR
    P1[Phase 1 und 2<br/>Grundlage, Anmeldung, Profile] --> P3[Phase 3<br/>Matching und Gruppenbildung]
    P3 --> P4[Phase 4<br/>Gruppenverwaltung, Blockieren,<br/>Melden, Moderation]
    P4 --> P5[Phase 5<br/>Chat in Echtzeit]
    P5 --> P6[Phase 6<br/>Medien, Push, Suche, Reaktionen,<br/>Einstellungen, PostgreSQL]
```

## 23. Datenmodell Phase 6 (Einstellungen, Push, Suche)

Ergänzt Abschnitt 17. Die Datenbank ist seit ADR-008 PostgreSQL.

```mermaid
erDiagram
    AspNetUsers ||--o| UserSettings : "Datenschutz, entsteht bei Bedarf"
    AspNetUsers ||--o{ PushSubscriptions : "Browser, die Mitteilungen bekommen"
    Devices ||--o| PushSubscriptions : "höchstens eines je Gerät"
    Messages ||--o| MessageSearch : "Suchzeile, nur nicht gelöschte"

    UserSettings {
        guid UserId PK
        bool SendReadReceipts "Vorgabe an, wirkt in beide Richtungen"
        bool SendTyping "Vorgabe an, wirkt in beide Richtungen"
        datetime UpdatedAt
    }
    PushSubscriptions {
        guid Id PK
        guid UserId FK
        guid DeviceId FK "abmelden oder widerrufen löscht"
        string Endpoint "eindeutig, nur bekannte Push-Dienste"
        string P256dh "Schlüssel des Browsers"
        string Auth "Geheimnis des Abonnements"
    }
    MessageSearch {
        guid MessageId PK "löscht mit der Nachricht (CASCADE)"
        guid ConversationId
        tsvector Document "Text und Dateiname, GIN-Index"
    }
```

`MessageSearch` ist kein Teil des EF-Modells, sondern reines SQL (Migration `MessageSearch`). Trigger auf `Messages` und `MessageAttachments` halten es aktuell. Die Textsuch-Konfiguration `weeoo` ignoriert Akzente und stemmt nicht.

## 24. Sequenz: Neue Nachricht mit Push und Lesebestätigung

Zeigt, wie die Einstellungen aus Abschnitt 23 den Weg einer Nachricht verändern.

```mermaid
sequenceDiagram
    participant A as Absender (Browser)
    participant API as Messenger.Api
    participant DB as PostgreSQL
    participant Hub as SignalR
    participant Q as PushQueue
    participant P as PushDeliveryService
    participant S as Push-Dienst
    participant B as Empfänger (Browser)

    A->>API: POST /messages
    API->>DB: Nachricht speichern (Trigger füllt MessageSearch)
    API->>Hub: MessageCreated an alle Mitglieder
    API->>Q: Auftrag (Chat, Nachricht, Absender)
    API-->>A: 201 Created
    Hub-->>B: MessageCreated (Echtzeit, App offen)
    Q->>P: Auftrag
    P->>DB: Empfänger bestimmen (aktiv, ohne Absender, Stumme, Blockierende)
    P->>DB: Abonnements der aktiven Geräte
    P->>S: verschlüsselte Mitteilung (Titel, nie der Text)
    Note over B: Service Worker zeigt sie nicht,<br/>wenn WeeOo sichtbar ist
    B->>API: POST /read
    API->>DB: LastReadSeq immer, LastReadSharedSeq nur mit Lesebestätigung
    API->>Hub: StatusChanged an den Absender
    A->>API: GET Nachrichten (Status "Gelesen" nur, wenn der Absender selbst Bestätigungen sendet)
```
