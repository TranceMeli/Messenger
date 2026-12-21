using Messenger.Application.Auth.Dtos;
using Messenger.Domain.Users;

namespace Messenger.Application.Auth;

/// <summary>
/// Interne Antwort der Auth-Use-Cases, inklusive Klartext-Refresh-Token.
/// Die API entscheidet, wie er übertragen wird (Cookie oder Body). Kein DTO nach außen.
/// </summary>
/// <summary>Ergebnis der Registrierung: eine Sitzung, oder (bei nötiger Bestätigung) nur die Zusage, dass eine Mail unterwegs ist.</summary>
public sealed record RegisterOutcome(AuthResult? Auth, string Email)
{
    public bool ConfirmationRequired => Auth is null;
}

public sealed record AuthResult(
    string AccessToken,
    int AccessTokenExpiresInSeconds,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserDto User,
    Guid DeviceId,
    DevicePlatform Platform);
