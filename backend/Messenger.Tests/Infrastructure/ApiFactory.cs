using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Messenger.Tests.Infrastructure;

/// <summary>
/// Startet die echte API gegen eine frische SQLite-Datei pro Factory. Konfiguration läuft über
/// Umgebungsvariablen, weil Program.cs einige Optionen schon beim Start liest. Deshalb laufen die Tests nicht parallel.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"weeoo-test-{Guid.NewGuid():N}.db");

    /// <summary>Eigener Medienordner je Factory, damit Tests sich keine Dateien teilen und nichts im Projekt liegen bleibt.</summary>
    public string MediaPath { get; } = Path.Combine(Path.GetTempPath(), $"weeoo-media-{Guid.NewGuid():N}");

    public const string Csrf = "X-WeeOo-Csrf";

    public ApiFactory() : this(1000)
    {
    }

    private readonly int _authPermitLimit;

    protected ApiFactory(int authPermitLimit)
    {
        _authPermitLimit = authPermitLimit;
        ApplyEnvironment();
    }

    /// <summary>
    /// Setzt die Prozess-Umgebung für diese Factory. Muss vor dem Erzeugen eines weiteren Hosts erneut aufgerufen werden,
    /// wenn zwischendurch eine andere Factory die Variablen überschrieben hat.
    /// </summary>
    public void ApplyEnvironment()
    {
        Set("Jwt__SigningKey", "TEST-signing-key-for-integration-tests-0123456789");
        Set("ConnectionStrings__Default", $"Data Source={_dbPath}");
        Set("Database__MigrateOnStartup", "true");
        Set("Media__RootPath", MediaPath);
        // Die Tests rufen den Matching-Lauf selbst auf. Ein Job im Hintergrund würde ihre Daten unbemerkt verändern.
        Set("Matching__JobEnabled", "false");
        Set("Groups__JobEnabled", "false");
        Set("Https__RedirectEnabled", "false");
        Set("Auth__CookieSecure", "false");
        Set("Auth__AllowedOrigins__0", "http://localhost:5173");
        Set("RateLimiting__AuthPermitLimit", _authPermitLimit.ToString());
    }

    private static void Set(string key, string value) => Environment.SetEnvironmentVariable(key, value);

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Testing");

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        try
        {
            File.Delete(_dbPath);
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
