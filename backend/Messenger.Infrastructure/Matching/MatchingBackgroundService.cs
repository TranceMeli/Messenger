using Messenger.Application.Matching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Matching;

/// <summary>
/// Führt den Matching-Lauf regelmäßig aus (ADR-003). Ein Fehler in einem Lauf beendet den Job nicht,
/// der nächste Lauf versucht es erneut.
/// </summary>
public sealed class MatchingBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<MatchingJobOptions> options,
    ILogger<MatchingBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.JobEnabled)
        {
            logger.LogInformation("Matching-Job ist ausgeschaltet.");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.RunIntervalSeconds));
        using var timer = new PeriodicTimer(interval);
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
            await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Bewusst nur der Fehler selbst, keine Nutzerdaten.
            logger.LogError(ex, "Matching-Lauf ist fehlgeschlagen. Der nächste Lauf versucht es erneut.");
        }
    }
}
