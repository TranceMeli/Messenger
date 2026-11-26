namespace Messenger.Infrastructure.Auth;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "weeoo-api";
    public string Audience { get; set; } = "weeoo-clients";

    /// <summary>Mindestens 32 Zeichen. In Produktion nur per Umgebungsvariable/Secret setzen, nie einchecken.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>
    /// Zeitfenster, in dem die erneute Nutzung eines gerade rotierten Tokens als Parallelanfrage
    /// (z. B. zwei Tabs) gilt und nicht als Diebstahl.
    /// </summary>
    public int RefreshReuseGraceSeconds { get; set; } = 10;
}
