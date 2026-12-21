using Microsoft.AspNetCore.Identity;

namespace Messenger.Infrastructure.Auth;

/// <summary>Konto-Einstellungen: Bestätigung der E-Mail-Adresse, Links in Mails, lokales Postfach, Moderationsteam (ADR-010).</summary>
public class AccountOptions
{
    public const string SectionName = "Account";

    /// <summary>Anmelden verlangt eine bestätigte E-Mail-Adresse. Die Registrierung gibt dann noch keine Sitzung aus.</summary>
    public bool RequireEmailConfirmation { get; set; } = true;

    /// <summary>Wie lange der Bestätigungslink gilt.</summary>
    public int ConfirmationTokenHours { get; set; } = 24;

    /// <summary>Wie lange der Link zum Zurücksetzen gilt.</summary>
    public int ResetTokenMinutes { get; set; } = 60;

    /// <summary>Adresse der Web-App, auf die die Links in den Mails zeigen.</summary>
    public string PublicUrl { get; set; } = "http://localhost:5173";

    /// <summary>
    /// Das lokale Postfach (GET /api/dev/mailbox) ist erreichbar. Nur für die Entwicklung gedacht: Wer es erreicht, liest
    /// alle Bestätigungs- und Reset-Links.
    /// </summary>
    public bool LocalMailboxEnabled { get; set; }

    /// <summary>Wer sich mit einer dieser (bestätigten) Adressen anmeldet, gehört zum Moderationsteam der App.</summary>
    public List<string> AppModeratorEmails { get; set; } = [];
}

/// <summary>Eigener Anbieter für Links zum Zurücksetzen, damit sie kürzer gelten als Bestätigungslinks.</summary>
public sealed class ResetPasswordTokenProviderOptions : DataProtectionTokenProviderOptions;
