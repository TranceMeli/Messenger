namespace Messenger.Domain.Matching.Engine;

/// <summary>Vorschlag für eine neue Gruppe aus dem Pool wartender Nutzer.</summary>
/// <param name="MemberIds">Alle vorgeschlagenen Mitglieder in der Reihenfolge, in der sie aufgenommen wurden.</param>
/// <param name="Mode">Modus des ersten Mitglieds, in dem die Gruppe gebildet wurde.</param>
/// <param name="TargetSize">Größenrichtwert der neuen Gruppe.</param>
/// <param name="SharedInterestIds">Gemeinsame Interessen, stärkste zuerst. Grundlage für den Gruppennamen.</param>
/// <param name="DominantCategoryId">Wichtigster Themenbereich. Daraus ergibt sich die Themenfarbe der Gruppe.</param>
/// <param name="MemberScores">Für jedes Mitglied die Bewertung gegen den Rest. Sie liefert die Gründe der Zuordnung.</param>
public sealed record GroupProposal(
    IReadOnlyList<Guid> MemberIds,
    MatchingMode Mode,
    int TargetSize,
    IReadOnlyList<int> SharedInterestIds,
    int? DominantCategoryId,
    GroupAssessment Assessment,
    IReadOnlyDictionary<Guid, MatchScore> MemberScores);
