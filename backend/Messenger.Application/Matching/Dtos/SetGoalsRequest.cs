namespace Messenger.Application.Matching.Dtos;

public sealed record SetGoalsRequest(IReadOnlyList<int> GoalIds);
