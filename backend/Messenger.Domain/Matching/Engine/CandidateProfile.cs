namespace Messenger.Domain.Matching.Engine;

/// <summary>
/// Alles, was die Engine über einen Nutzer wissen muss. Bewusst eine reine Datenstruktur ohne Datenbankbezug,
/// damit sich das Matching mit beliebigen Testprofilen prüfen lässt.
/// </summary>
public sealed record CandidateProfile(
    Guid UserId,
    IReadOnlySet<int> InterestIds,
    IReadOnlySet<int> GoalIds,
    MatchingMode Mode = MatchingMode.Combined,
    GroupSizePreference GroupSize = GroupSizePreference.Medium,
    OpennessLevel Openness = OpennessLevel.Medium,
    ConversationIntensity Intensity = ConversationIntensity.Normal,
    ActivityTimes ActivityTimes = ActivityTimes.None,
    bool AllowAssignments = true,
    IReadOnlySet<Guid>? LeftGroupIds = null);
