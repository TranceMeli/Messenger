namespace Messenger.Domain.Users;

/// <summary>
/// Das Push-Abonnement eines Browsers (Web Push, ADR-007). Gehört zu genau einem Gerät: Wird das Gerät abgemeldet oder
/// widerrufen, verschwindet sein Abonnement, und es kommen keine Mitteilungen mehr an. Die Adresse (<see cref="Endpoint"/>)
/// und die Schlüssel sind Geheimnisse des Browsers und werden nie an andere ausgeliefert.
/// </summary>
public class PushSubscription
{
    public const int EndpointMaxLength = 2000;
    public const int KeyMaxLength = 200;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }

    /// <summary>Die Adresse beim Push-Dienst des Browsers. Eindeutig: Ein Browser hat nur ein Abonnement.</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>Öffentlicher Schlüssel des Browsers (base64url), mit dem die Mitteilung verschlüsselt wird.</summary>
    public string P256dh { get; set; } = string.Empty;

    /// <summary>Geheimnis des Abonnements (base64url).</summary>
    public string Auth { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
