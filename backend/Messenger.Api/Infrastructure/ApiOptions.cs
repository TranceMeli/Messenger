namespace Messenger.Api.Infrastructure;

public class AuthCookieOptions
{
    public const string SectionName = "Auth";

    public string CookieName { get; set; } = "weeoo_rt";

    /// <summary>Muss in Produktion true sein. Nur für lokale Entwicklung über http abschaltbar.</summary>
    public bool CookieSecure { get; set; } = true;

    /// <summary>Pfad, auf den der Refresh-Cookie begrenzt ist (ADR-001).</summary>
    public string CookiePath { get; set; } = "/api/auth";

    /// <summary>Erlaubte Web-Origins für CORS und die Origin-Prüfung gegen CSRF.</summary>
    public string[] AllowedOrigins { get; set; } = [];
}

public class RateLimitOptions
{
    public const string SectionName = "RateLimiting";

    public int AuthPermitLimit { get; set; } = 10;
    public int AuthWindowSeconds { get; set; } = 60;
}
