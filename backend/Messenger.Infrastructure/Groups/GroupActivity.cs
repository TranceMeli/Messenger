using Messenger.Application.Groups;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Groups;

/// <summary>Einstellungen zur Aktivität von Gruppen (Konfigurationsabschnitt „Groups“).</summary>
public sealed class GroupActivityOptions
{
    public const string SectionName = "Groups";

    /// <summary>Nach so vielen Tagen ohne Nachricht, Beitritt oder Austritt gilt eine Gruppe als ruhig.</summary>
    public int InactiveAfterDays { get; set; } = 30;

    /// <summary>Abstand zwischen zwei Prüfungen in Sekunden.</summary>
    public int CheckIntervalSeconds { get; set; } = 3600;

    /// <summary>Schaltet den Job ab. Die Integrationstests rufen die Prüfung direkt auf.</summary>
    public bool JobEnabled { get; set; } = true;
}

/// <summary>
/// Markiert ruhige Gruppen als <c>Inactive</c>. Das ist nur eine Anzeige („ruhig“): Die Gruppe bleibt bestehen, nimmt
/// weiter Mitglieder auf, und die nächste Nachricht oder ein Beitritt macht sie wieder <c>Active</c>. Gelöscht wird nichts.
/// </summary>
public sealed class GroupActivityService(AppDbContext db, IOptions<GroupActivityOptions> options, TimeProvider time)
    : IGroupActivityService
{
    public async Task<int> MarkQuietGroupsAsync(CancellationToken ct)
    {
        var cutoff = time.GetUtcNow().UtcDateTime.AddDays(-Math.Max(1, options.Value.InactiveAfterDays));
        // Archivierte Gruppen (ohne Mitglieder) bleiben, was sie sind.
        return await db.Groups
            .Where(g => g.Status == GroupStatus.Active && g.LastActivityAt < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, GroupStatus.Inactive), ct);
    }
}

public sealed class GroupActivityBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<GroupActivityOptions> options,
    ILogger<GroupActivityBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.JobEnabled)
        {
            logger.LogInformation("Aktivitäts-Job ist ausgeschaltet.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.CheckIntervalSeconds)));
        try
        {
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Normales Herunterfahren.
        }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var marked = await scope.ServiceProvider.GetRequiredService<IGroupActivityService>().MarkQuietGroupsAsync(ct);
            if (marked > 0)
            {
                logger.LogInformation("{Count} Gruppe(n) als ruhig markiert.", marked);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Aktivitätsprüfung ist fehlgeschlagen. Die nächste Prüfung versucht es erneut.");
        }
    }
}
