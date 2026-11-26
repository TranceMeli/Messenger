namespace Messenger.Domain.Matching.Engine;

/// <summary>
/// Alles, was die Engine über einen Nutzer wissen muss. Bewusst eine reine Datenstruktur ohne Datenbankbezug,
/// damit sich das Matching mit beliebigen Testprofilen prüfen lässt.
/// </summary>
/// <remarks>
/// <c>BlockedUserIds</c>: alle Nutzer, mit denen dieser Nutzer nie in einer Gruppe sein soll
/// (selbst blockiert oder von ihnen blockiert).
/// </remarks>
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
    IReadOnlySet<Guid>? LeftGroupIds = null,
    IReadOnlySet<Guid>? BlockedUserIds = null)
{
    /// <summary>
    /// Ob die beiden nicht in dieselbe Gruppe sollen, weil einer den anderen blockiert hat. Geprüft wird in beide
    /// Richtungen, damit es nicht darauf ankommt, wessen Profil die Blockliste vollständig enthält.
    /// </summary>
    public bool ConflictsWith(CandidateProfile other) =>
        BlockedUserIds?.Contains(other.UserId) == true || other.BlockedUserIds?.Contains(UserId) == true;
}
