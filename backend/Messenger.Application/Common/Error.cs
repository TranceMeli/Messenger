namespace Messenger.Application.Common;

public sealed record Error(ErrorCode Code, string Message, IReadOnlyDictionary<string, string[]>? Details = null);
