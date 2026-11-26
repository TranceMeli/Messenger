namespace Messenger.Application.Auth.Dtos;

public sealed record DeviceDto(
    Guid Id,
    string Platform,
    string Name,
    DateTime CreatedAt,
    DateTime LastSeenAt,
    bool IsCurrent);
