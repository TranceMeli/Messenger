namespace Messenger.Application.Auth.Dtos;

/// <summary>Antwort der API an den Client. Der Refresh Token ist nur bei nativen Clients gesetzt.</summary>
public sealed record AuthResponse(
    string AccessToken,
    int ExpiresIn,
    UserDto User,
    Guid DeviceId,
    string? RefreshToken);
