using Messenger.Domain.Users;

namespace Messenger.Application.Auth.Dtos;

public sealed record RegisterRequest(
    string Email,
    string Password,
    string DisplayName,
    DevicePlatform Platform,
    string DeviceIdentifier,
    string? DeviceName);
