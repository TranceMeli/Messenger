using Messenger.Application.Matching;

namespace Messenger.Infrastructure.Matching;

/// <summary>Zustand lebt nur im Arbeitsspeicher. Nach einem Neustart zeigt die Oberfläche bis zum nächsten Lauf „noch nicht geprüft“.</summary>
public sealed class MatchingRunState : IMatchingRunState
{
    private long _lastRunTicks;

    public DateTime? LastRunAt
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastRunTicks);
            return ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

    public void Record(DateTime finishedAtUtc) => Interlocked.Exchange(ref _lastRunTicks, finishedAtUtc.Ticks);
}
