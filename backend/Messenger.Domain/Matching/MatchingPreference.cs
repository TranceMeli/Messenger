namespace Messenger.Domain.Matching;

/// <summary>Matching-Einstellungen eines Nutzers. Alle Angaben sind optional und haben sinnvolle Vorgaben.</summary>
public class MatchingPreference
{
    public Guid UserId { get; set; }
    public MatchingMode Mode { get; set; } = MatchingMode.Combined;
    public GroupSizePreference GroupSize { get; set; } = GroupSizePreference.Medium;
    public OpennessLevel Openness { get; set; } = OpennessLevel.Medium;
    public ConversationIntensity Intensity { get; set; } = ConversationIntensity.Normal;
    public ActivityTimes ActivityTimes { get; set; } = ActivityTimes.None;

    /// <summary>Pausiert neue Zuordnungen, ohne bestehende Mitgliedschaften zu berühren.</summary>
    public bool AllowAssignments { get; set; } = true;

    /// <summary>
    /// Zeitpunkt, zu dem das Onboarding abgeschlossen wurde. Erst ab dann gehört der Nutzer zum Pool,
    /// aus dem der Matching-Job Gruppen bildet. <c>null</c> heißt: Onboarding noch offen.
    /// </summary>
    public DateTime? OnboardingCompletedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
