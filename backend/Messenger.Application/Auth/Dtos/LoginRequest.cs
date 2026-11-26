using Messenger.Domain.Users;

namespace Messenger.Application.Auth.Dtos;

public sealed record LoginRequest(
    string Email,
    string Password,
    DevicePlatform Platform,
    string DeviceIdentifier,
    string? DeviceName);
