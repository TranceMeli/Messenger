namespace Messenger.Domain.Matching;

/// <summary>
/// Ein Grund für eine Zuordnung. Gespeichert wird ein Code plus Details, nicht der fertige Satz,
/// damit Texte später übersetzt und geändert werden können, ohne Altdaten anzufassen.
/// </summary>
public sealed record MatchReason(string Code, IReadOnlyList<string> Items);

public static class MatchReasonCodes
{
    public const string SharedInterests = "shared_interests";
    public const string SharedGoals = "shared_goals";
    public const string SimilarActivityTimes = "similar_activity_times";
    public const string GroupSizeFit = "group_size_fit";
    public const string ComplementaryInterests = "complementary_interests";
    public const string NewPerspectives = "new_perspectives";
}
