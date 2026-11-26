namespace Messenger.Application.Matching;

/// <summary>
/// Ein Matching-Lauf (ADR-003): ordnet wartende Nutzer bestehenden Gruppen zu und bildet aus dem Rest neue Gruppen.
/// Idempotent. Ein weiterer Aufruf ohne neue Nutzer ändert nichts. Es läuft immer nur ein Lauf gleichzeitig.
/// </summary>
public interface IMatchingRunService
{
    Task<MatchingRunResult> RunAsync(CancellationToken ct);
}
