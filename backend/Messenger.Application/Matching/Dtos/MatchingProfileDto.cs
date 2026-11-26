namespace Messenger.Application.Matching.Dtos;

/// <summary>Alles, was der Nutzer für das Matching angegeben hat, in einer Antwort.</summary>
public sealed record MatchingProfileDto(
    IReadOnlyList<int> InterestIds,
    IReadOnlyList<int> GoalIds,
    PreferencesDto Preferences,
    bool OnboardingCompleted);
