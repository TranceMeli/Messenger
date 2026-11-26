using Messenger.Domain.Matching;

namespace Messenger.Application.Matching.Dtos;

public sealed record UpdatePreferencesRequest(
    MatchingMode Mode,
    GroupSizePreference GroupSize,
    OpennessLevel Openness,
    ConversationIntensity Intensity,
    IReadOnlyList<ActivityTimes> ActivityTimes,
    bool AllowAssignments);
