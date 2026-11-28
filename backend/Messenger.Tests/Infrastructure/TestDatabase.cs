using System.Collections.Concurrent;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Messenger.Tests.Infrastructure;

/// <summary>
/// Die Datenbanken der Tests (ADR-008). Je Testlauf wird eine Vorlage einmal migriert, und jede Factory klont sie in
/// Sekundenbruchteilen und löscht den Klon danach. So läuft jeder Test gegen echtes PostgreSQL mit frischem Stand, ohne
/// dass bei rund 800 Tests jedes Mal alle Migrationen laufen. Das Klonen dauert auf Windows rund anderthalb Sekunden,
/// deshalb legt ein Hintergrundfaden die nächsten Klone schon an, während der aktuelle Test läuft, und gelöscht wird
/// ebenfalls im Hintergrund.
/// </summary>
public static class TestDatabase
{
    /// <summary>Server, Benutzer und Passwort ohne Datenbankname, zum Beispiel <c>Host=localhost;Username=postgres;Password=…</c>.</summary>
    public const string EnvironmentVariable = "TEST_POSTGRES";

    private const string Template = "weeoo_test_template";
    private const string ClonePrefix = "weeoo_t_";
    private const int PrecreatedClones = 3;
    private static readonly object Gate = new();
    private static readonly BlockingCollection<string> Ready = new(PrecreatedClones - 1);
    private static readonly ConcurrentBag<Task> Cleanup = [];
    private static bool _templateReady;
    private static volatile bool _stopping;

    private static string Server
    {
        get
        {
            var value = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException(
                    $"Die Tests brauchen PostgreSQL. Setze die Umgebungsvariable {EnvironmentVariable}, zum Beispiel " +
                    "\"Host=localhost;Port=5432;Username=postgres;Password=…\" (ohne Datenbankname), und öffne danach ein neues Terminal.");
            }

            return value;
        }
    }

    /// <summary>Verbindung für Verwaltung (Anlegen, Löschen, Migrieren): ohne Pool, damit nach dem Schließen keine Sitzung an der Datenbank hängt.</summary>
    private static string For(string database) =>
        new NpgsqlConnectionStringBuilder(Server) { Database = database, Pooling = false }.ConnectionString;

    /// <summary>Verbindung für die API im Test: mit Pool wie im Betrieb. Ohne ihn kostete jede Anfrage mehrere neue Verbindungen (je rund 0,2 s).</summary>
    private static string ForApi(string database) =>
        new NpgsqlConnectionStringBuilder(Server) { Database = database, Pooling = true, MaxPoolSize = 10 }.ConnectionString;

    private static void Execute(string database, string sql)
    {
        using var connection = new NpgsqlConnection(For(database));
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    /// <summary>Gibt eine frische Datenbank (Klon der migrierten Vorlage) und ihre Verbindungszeichenfolge zurück.</summary>
    public static string Create(out string name)
    {
        EnsureTemplate();
        name = Ready.Take();
        return ForApi(name);
    }

    public static void Drop(string name)
    {
        // Die Verbindungen des Tests zuerst schließen. Das Löschen selbst läuft im Hintergrund und hält den nächsten Test nicht auf.
        NpgsqlConnection.ClearAllPools();
        Cleanup.Add(Task.Run(() => DropNow(name)));
    }

    private static void DropNow(string name)
    {
        try
        {
            Execute("postgres", $"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
        }
        catch (PostgresException)
        {
            // Aufräumen ist best effort. Übrig gebliebene Klone räumt der nächste Lauf weg.
        }
    }

    /// <summary>Legt Klone vor, bis der Prozess endet. Es wird immer nur einer zugleich angelegt (die Vorlage darf dabei nicht benutzt werden).</summary>
    private static void ProduceClones()
    {
        while (!_stopping)
        {
            var name = ClonePrefix + Guid.NewGuid().ToString("N");
            Execute("postgres", $"CREATE DATABASE \"{name}\" TEMPLATE {Template}");
            Ready.Add(name);
        }
    }

    private static void RemoveLeftovers()
    {
        _stopping = true;
        Task.WaitAll(Cleanup.ToArray(), TimeSpan.FromSeconds(30));
        while (Ready.TryTake(out var name))
        {
            DropNow(name);
        }
    }

    private static void EnsureTemplate()
    {
        lock (Gate)
        {
            if (_templateReady)
            {
                return;
            }

            // Reste abgebrochener Läufe weg, dann die Vorlage neu bauen: Sie muss zu den aktuellen Migrationen passen.
            using (var connection = new NpgsqlConnection(For("postgres")))
            {
                connection.Open();
                var stale = new List<string>();
                using (var list = new NpgsqlCommand(
                           "SELECT datname FROM pg_database WHERE datname LIKE 'weeoo\\_t\\_%' OR datname = 'weeoo_test_template'", connection))
                using (var reader = list.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        stale.Add(reader.GetString(0));
                    }
                }

                foreach (var name in stale)
                {
                    using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection);
                    drop.ExecuteNonQuery();
                }
            }

            Execute("postgres", $"CREATE DATABASE {Template}");
            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(For(Template)).Options;
            using (var db = new AppDbContext(options))
            {
                db.Database.Migrate();
            }

            // Ein Klon braucht eine Vorlage ohne offene Verbindungen.
            NpgsqlConnection.ClearAllPools();
            _templateReady = true;
            new Thread(ProduceClones) { IsBackground = true, Name = "TestDatabase.Clones" }.Start();
            AppDomain.CurrentDomain.ProcessExit += (_, _) => RemoveLeftovers();
        }
    }
}
