using Messenger.Domain.Matching;

namespace Messenger.Application.Matching.Dtos;

/// <param name="ActivityTimes">Einzelne Zeiten statt Flags, damit der JSON-Vertrag lesbar bleibt.</param>
public sealed record PreferencesDto(
    MatchingMode Mode,
    GroupSizePreference GroupSize,
    OpennessLevel Openness,
    ConversationIntensity Intensity,
    IReadOnlyList<ActivityTimes> ActivityTimes,
    bool AllowAssignments);
