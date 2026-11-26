using Messenger.Application.Auth.Dtos;
using Messenger.Domain.Users;

namespace Messenger.Application.Auth;

/// <summary>
/// Interne Antwort der Auth-Use-Cases, inklusive Klartext-Refresh-Token.
/// Die API entscheidet, wie er übertragen wird (Cookie oder Body). Kein DTO nach außen.
/// </summary>
public sealed record AuthResult(
    string AccessToken,
    int AccessTokenExpiresInSeconds,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserDto User,
    Guid DeviceId,
    DevicePlatform Platform);
