namespace Messenger.Domain.Users;

/// <summary>
/// Rotierender Refresh Token pro Gerät. Der Klartext-Token wird nie gespeichert, nur sein SHA-256-Hash (ADR-001).
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }
    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Gesetzt, sobald der Token gegen einen neuen eingetauscht wurde (Rotation).</summary>
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAt;
}
