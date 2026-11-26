namespace Messenger.Application.Groups.Dtos;

/// <summary>Ein Grund für die Zuordnung. Das Frontend macht aus Code und Details einen deutschen Satz.</summary>
public sealed record MatchReasonDto(string Code, IReadOnlyList<string> Items);
