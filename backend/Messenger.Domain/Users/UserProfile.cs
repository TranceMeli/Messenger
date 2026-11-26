namespace Messenger.Domain.Users;

/// <summary>
/// Öffentlich sichtbare Profilangaben eines Nutzers. Gehört 1:1 zu einem Identity-User (UserId).
/// Die Sichtbarkeits-Flags steuern, was andere Gruppenmitglieder sehen (Abschnitt 3.3 des Prompts).
/// </summary>
public class UserProfile
{
    public const int DisplayNameMaxLength = 50;
    public const int BioMaxLength = 280;

    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? AvatarUrl { get; set; }
    public string Language { get; set; } = "de";
    public string TimeZone { get; set; } = "Europe/Berlin";

    public bool ShowBio { get; set; } = true;
    public bool ShowLanguageAndTimeZone { get; set; }
    public bool ShowLastSeen { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
