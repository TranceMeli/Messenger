namespace Messenger.Application.Matching.Dtos;

public sealed record SetInterestsRequest(IReadOnlyList<int> InterestIds);
