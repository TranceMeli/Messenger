# UML-Diagramme (Stand: Phase 1 und 2)

Die Diagramme sind in Mermaid geschrieben und werden von GitHub, VS Code (Markdown-Vorschau mit Mermaid-Erweiterung) und vielen Markdown-Viewern direkt gerendert.
Sie bilden den **tatsächlichen Code-Stand** ab. Matching, Gruppen und Chat sind noch nicht enthalten.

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

    DB[("SQLite<br/>weeoo.db")]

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
    participant DB as SQLite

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
    participant DB as SQLite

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
    participant DB as SQLite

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
