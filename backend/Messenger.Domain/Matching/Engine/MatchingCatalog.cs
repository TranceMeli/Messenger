namespace Messenger.Domain.Matching.Engine;

/// <summary>
/// Nachschlagetabellen für Interessen, Kategorien und Ziele. Die Engine braucht sie für verständliche Gründe
/// („gemeinsame Interessen: Gaming“) und um Kategorien zu vergleichen.
/// </summary>
public sealed record MatchingCatalog(
    IReadOnlyDictionary<int, string> InterestNames,
    IReadOnlyDictionary<int, int> InterestCategoryIds,
    IReadOnlyDictionary<int, string> CategoryNames,
    IReadOnlyDictionary<int, string> GoalNames)
{
    public string InterestName(int id) => InterestNames.GetValueOrDefault(id, $"#{id}");

    /// <summary>Kategorie eines Interesses oder <c>null</c>, wenn es nicht im Katalog steht.</summary>
    public int? CategoryOf(int interestId) =>
        InterestCategoryIds.TryGetValue(interestId, out var category) ? category : null;

    public string CategoryName(int id) => CategoryNames.GetValueOrDefault(id, $"#{id}");
    public string GoalName(int id) => GoalNames.GetValueOrDefault(id, $"#{id}");
}
