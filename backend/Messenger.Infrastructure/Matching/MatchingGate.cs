namespace Messenger.Infrastructure.Matching;

/// <summary>
/// Gemeinsame Sperre für alles, was die Zusammensetzung von Gruppen verändert: den Matching-Lauf und den Austritt.
/// So sieht ein Lauf nie eine Gruppe, die im selben Moment ihr letztes Mitglied verliert, und ordnet ihr niemanden zu.
/// Gilt nur innerhalb eines Prozesses: Laufen mehrere API-Instanzen, braucht es eine verteilte Sperre (ADR-003).
/// </summary>
internal static class MatchingGate
{
    public static readonly SemaphoreSlim Semaphore = new(1, 1);
}
