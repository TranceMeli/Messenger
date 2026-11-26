namespace Messenger.Infrastructure.Matching;

/// <summary>
/// Gemeinsame Sperre für alles, was die Zusammensetzung von Gruppen verändert: den Matching-Lauf und den Austritt.
/// So sieht ein Lauf nie eine Gruppe, die im selben Moment ihr letztes Mitglied verliert, und ordnet ihr niemanden zu.
/// Gilt innerhalb eines Prozesses. Bei mehreren API-Instanzen braucht es später eine verteilte Sperre (ADR-003).
/// </summary>
internal static class MatchingGate
{
    public static readonly SemaphoreSlim Semaphore = new(1, 1);
}
