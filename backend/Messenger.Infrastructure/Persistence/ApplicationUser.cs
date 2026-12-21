using Microsoft.AspNetCore.Identity;

namespace Messenger.Infrastructure.Persistence;

/// <summary>
/// Identity-Benutzer. Liegt bewusst in der Infrastruktur, damit die Domain frei von Identity-Abhängigkeiten bleibt.
/// Fachliche Profildaten stehen in <see cref="Messenger.Domain.Users.UserProfile"/>.
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Gehört zum Moderationsteam der ganzen App (ADR-010). Gesetzt wird es nur über die Konfiguration, nie durch Nutzer.</summary>
    public bool IsAppModerator { get; set; }
}
