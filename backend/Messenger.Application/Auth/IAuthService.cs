using Messenger.Application.Auth.Dtos;
using Messenger.Application.Common;

namespace Messenger.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthResult>> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<Result<AuthResult>> LoginAsync(LoginRequest request, CancellationToken ct);

    /// <param name="refreshToken">Klartext-Token aus Cookie oder Request-Body.</param>
    /// <param name="viaCookie">true, wenn der Token aus dem HttpOnly-Cookie stammt. Der Transportweg muss zur Geräteplattform passen.</param>
    Task<Result<AuthResult>> RefreshAsync(string refreshToken, bool viaCookie, CancellationToken ct);

    /// <summary>Widerruft das Gerät, zu dem der Refresh Token gehört. Unbekannte Tokens sind kein Fehler.</summary>
    Task<Result> LogoutAsync(string? refreshToken, CancellationToken ct);
}
