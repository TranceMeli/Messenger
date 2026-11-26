namespace Messenger.Application.Matching;

/// <summary>Grenzwerte für Nutzerangaben im Matching. Das Frontend spiegelt sie für schnelles Feedback.</summary>
public static class MatchingPolicy
{
    /// <summary>Mindestangabe im Onboarding (ADR-003). Weniger Interessen ergeben kein belastbares Matching.</summary>
    public const int MinInterests = 3;

    public const int MaxInterests = 30;
}
