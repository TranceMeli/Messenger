namespace Messenger.Domain.Matching.Engine;

/// <summary>Bewertung eines Nutzers für eine Gruppe.</summary>
/// <param name="Value">Gewichtete Passung von 0 bis 1.</param>
/// <param name="Reasons">Gründe in verständlicher Form (Code plus Details), nach Wichtigkeit sortiert.</param>
/// <param name="Components">Einzelwerte je Kriterium (0 bis 1). Fehlende optionale Angaben tauchen hier nicht auf.</param>
public sealed record MatchScore(
    double Value,
    IReadOnlyList<MatchReason> Reasons,
    IReadOnlyDictionary<string, double> Components);

/// <summary>Namen der Kriterien in <see cref="MatchScore.Components"/>.</summary>
public static class ScoreComponent
{
    public const string Interests = "interests";
    public const string Goals = "goals";
    public const string ActivityTimes = "activity_times";
    public const string GroupSize = "group_size";
    public const string Intensity = "intensity";
    public const string Diversity = "diversity";
}
