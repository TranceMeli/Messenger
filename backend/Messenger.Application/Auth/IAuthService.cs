using Messenger.Application.Auth.Dtos;
using Messenger.Application.Common;

namespace Messenger.Application.Auth;

public interface IAuthService
{
    Task<Result<RegisterOutcome>> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<Result<AuthResult>> LoginAsync(LoginRequest request, CancellationToken ct);

    /// <param name="refreshToken">Klartext-Token aus Cookie oder Request-Body.</param>
    /// <param name="viaCookie">true, wenn der Token aus dem HttpOnly-Cookie stammt. Der Transportweg muss zur Geräteplattform passen.</param>
    Task<Result<AuthResult>> RefreshAsync(string refreshToken, bool viaCookie, CancellationToken ct);

    /// <summary>Bestätigt die E-Mail-Adresse mit dem Link aus der Mail. Ungültige, abgelaufene und benutzte Links ergeben denselben Fehler.</summary>
    Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct);

    /// <summary>Schickt die Bestätigungsmail erneut. Antwortet immer gleich, damit niemand Adressen erraten kann.</summary>
    Task<Result> ResendConfirmationAsync(string email, CancellationToken ct);

    /// <summary>Schickt eine Mail zum Zurücksetzen. Antwortet immer gleich, auch bei unbekannter Adresse.</summary>
    Task<Result> ForgotPasswordAsync(string email, CancellationToken ct);

    /// <summary>Setzt das Passwort mit dem Link aus der Mail. Beendet alle Sitzungen und hebt eine Sperre auf.</summary>
    Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct);

    /// <summary>Widerruft das Gerät, zu dem der Refresh Token gehört. Unbekannte Tokens sind kein Fehler.</summary>
    Task<Result> LogoutAsync(string? refreshToken, CancellationToken ct);
}
