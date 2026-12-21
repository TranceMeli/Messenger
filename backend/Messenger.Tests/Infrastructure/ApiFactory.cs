using Messenger.Application.Push;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Messenger.Tests.Infrastructure;

/// <summary>
/// Startet die echte API gegen eine frische PostgreSQL-Datenbank pro Factory (siehe <see cref="TestDatabase"/>). Konfiguration läuft über
/// Umgebungsvariablen, weil Program.cs einige Optionen schon beim Start liest. Deshalb laufen die Tests nicht parallel.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    /// <summary>Eigener Medienordner je Factory, damit Tests sich keine Dateien teilen und nichts im Projekt liegen bleibt.</summary>
    public string MediaPath { get; } = Path.Combine(Path.GetTempPath(), $"weeoo-media-{Guid.NewGuid():N}");

    public const string Csrf = "X-WeeOo-Csrf";

    public ApiFactory() : this(1000)
    {
    }

    private readonly int _authPermitLimit;

    /// <summary>Konto-Einstellungen der Tests. Vorgabe: ohne Bestätigungspflicht (so bleiben alle Tests einfach), lokales Postfach an.</summary>
    public sealed record AccountSettings(bool RequireConfirmation = false, bool Mailbox = true, string? Moderator = null);

    private readonly AccountSettings _account;

    protected ApiFactory(int authPermitLimit) : this(authPermitLimit, new AccountSettings())
    {
    }

    protected ApiFactory(AccountSettings account) : this(1000, account)
    {
    }

    protected ApiFactory(int authPermitLimit, AccountSettings account)
    {
        _account = account;
        _authPermitLimit = authPermitLimit;
        _connectionString = TestDatabase.Create(out _databaseName);
        ApplyEnvironment();
    }

    /// <summary>
    /// Setzt die Prozess-Umgebung für diese Factory. Muss vor dem Erzeugen eines weiteren Hosts erneut aufgerufen werden,
    /// wenn zwischendurch eine andere Factory die Variablen überschrieben hat.
    /// </summary>
    public void ApplyEnvironment()
    {
        Set("Jwt__SigningKey", "TEST-signing-key-for-integration-tests-0123456789");
        Set("ConnectionStrings__Postgres", _connectionString);
        Set("Database__MigrateOnStartup", "true");
        Set("Media__RootPath", MediaPath);
        // Die Tests rufen den Matching-Lauf selbst auf. Ein Job im Hintergrund würde ihre Daten unbemerkt verändern.
        Set("Matching__JobEnabled", "false");
        Set("Groups__JobEnabled", "false");
        Set("Https__RedirectEnabled", "false");
        // Web Push mit frisch erzeugten Schlüsseln. Verschickt wird nie wirklich, siehe RecordingPushSender.
        Set("Push__PublicKey", TestPushKeys.PublicKey);
        Set("Push__PrivateKey", TestPushKeys.PrivateKey);
        Set("Auth__CookieSecure", "false");
        Set("Auth__AllowedOrigins__0", "http://localhost:5173");
        Set("RateLimiting__AuthPermitLimit", _authPermitLimit.ToString());
        Set("Account__RequireEmailConfirmation", _account.RequireConfirmation ? "true" : "false");
        Set("Account__LocalMailboxEnabled", _account.Mailbox ? "true" : "false");
        Set("Account__AppModeratorEmails__0", _account.Moderator ?? "");
    }

    private static void Set(string key, string value) => Environment.SetEnvironmentVariable(key, value);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IPushSender>();
            services.AddSingleton<RecordingPushSender>();
            services.AddSingleton<IPushSender>(sp => sp.GetRequiredService<RecordingPushSender>());
        });
    }

    /// <summary>Die VAPID-Schlüssel der Tests, einmal je Lauf erzeugt.</summary>
    public static (string PublicKey, string PrivateKey) TestPushKeys { get; } = NewKeys();

    private static (string, string) NewKeys()
    {
        var keys = WebPush.VapidHelper.GenerateVapidKeys();
        return (keys.PublicKey, keys.PrivateKey);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        TestDatabase.Drop(_databaseName);
        try
        {
            if (Directory.Exists(MediaPath))
            {
                Directory.Delete(MediaPath, recursive: true);
            }
        }
        catch (IOException)
        {
            // Aufräumen ist best effort.
        }
    }
}

/// <summary>Variante mit sehr niedrigem Rate Limit für den Rate-Limiting-Test.</summary>
public sealed class LimitedApiFactory() : ApiFactory(3);

/// <summary>Eine Factory mit eigenen Konto-Einstellungen (nicht als Klassen-Fixture gedacht, sondern für einzelne Tests).</summary>
public sealed class ConfiguredApiFactory(ApiFactory.AccountSettings account) : ApiFactory(account);
