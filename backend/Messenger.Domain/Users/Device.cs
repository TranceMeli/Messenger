namespace Messenger.Domain.Users;

public enum DevicePlatform
{
    Web = 0,
    Desktop = 1,
    Android = 2,
    Ios = 3,
}

/// <summary>Ein angemeldetes Gerät bzw. eine Browser-Sitzung (Abschnitt 9 des Prompts).</summary>
public class Device
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DevicePlatform Platform { get; set; }

    /// <summary>Vom Client erzeugte, nicht geheime Kennung (z. B. UUID aus localStorage).</summary>
    public string DeviceIdentifier { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    // Reserviert für native Push-Tokens (FCM, APNs) und Schlüssel der Ende-zu-Ende-Verschlüsselung, noch ungenutzt.
    // Web Push steht in PushSubscriptions.
    public string? PushToken { get; set; }
    public string? PublicKey { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }

    public bool IsRevoked => RevokedAt.HasValue;

    /// <summary>Web-Sitzungen übertragen den Refresh Token ausschließlich per HttpOnly-Cookie (ADR-001).</summary>
    public bool UsesCookieTransport => Platform == DevicePlatform.Web;
}
