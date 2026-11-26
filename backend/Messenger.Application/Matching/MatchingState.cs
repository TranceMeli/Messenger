namespace Messenger.Application.Matching;

public enum MatchingState
{
    /// <summary>Das Onboarding ist noch nicht abgeschlossen.</summary>
    NeedsOnboarding = 0,

    /// <summary>Im Pool, wartet auf eine passende Gruppe.</summary>
    Waiting = 1,

    /// <summary>Mindestens eine aktive Gruppenmitgliedschaft.</summary>
    InGroup = 2,
}
