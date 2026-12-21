using Messenger.Api.Infrastructure;
using Messenger.Application.Auth;
using Messenger.Application.Auth.Dtos;
using Messenger.Application.Common;
using Messenger.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth, IOptions<AuthCookieOptions> cookieOptions) : ControllerBase
{
    private readonly AuthCookieOptions _cookie = cookieOptions.Value;

    /// <summary>
    /// Legt das Konto an. Verlangt die Anwendung die Bestätigung der E-Mail-Adresse (Vorgabe), kommt <c>202</c> ohne
    /// Sitzung zurück und die Bestätigungsmail liegt im Postfach. Sonst wie bisher <c>200</c> mit Sitzung.
    /// </summary>
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var result = await auth.RegisterAsync(request, ct);
        if (!result.IsSuccess)
        {
            return result.Error!.ToActionResult();
        }

        if (result.Value.ConfirmationRequired)
        {
            Response.Headers.CacheControl = "no-store";
            return Accepted(new RegistrationPendingResponse(true, result.Value.Email));
        }

        var response = Respond(Result<AuthResult>.Success(result.Value.Auth!));
        return response.Result ?? Ok(response.Value);
    }

    [HttpPost("confirm-email")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request, CancellationToken ct)
    {
        var result = await auth.ConfirmEmailAsync(request.UserId, request.Token, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("resend-confirmation")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResendConfirmation(ResendConfirmationRequest request, CancellationToken ct)
    {
        await auth.ResendConfirmationAsync(request.Email, ct);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await auth.ForgotPasswordAsync(request.Email, ct);
        return NoContent();
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await auth.ResetPasswordAsync(request.UserId, request.Token, request.NewPassword, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Respond(await auth.LoginAsync(request, ct));

    /// <summary>
    /// Web: Refresh Token kommt aus dem HttpOnly-Cookie. Native Apps: Token im Body (<see cref="RefreshRequest"/>).
    /// </summary>
    [HttpPost("refresh")]
    [EnableRateLimiting("auth")]
    [RequireCsrfProtection]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshRequest? body, CancellationToken ct)
    {
        var cookieToken = Request.Cookies[_cookie.CookieName];
        var viaCookie = !string.IsNullOrEmpty(cookieToken);
        var token = viaCookie ? cookieToken : body?.RefreshToken;

        if (string.IsNullOrEmpty(token))
        {
            return new Error(ErrorCode.Unauthorized, "Keine Sitzung vorhanden.").ToActionResult();
        }

        var result = await auth.RefreshAsync(token, viaCookie, ct);
        if (!result.IsSuccess && viaCookie)
        {
            DeleteRefreshCookie();
        }

        return Respond(result);
    }

    [HttpPost("logout")]
    [RequireCsrfProtection]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest? body, CancellationToken ct)
    {
        var token = Request.Cookies[_cookie.CookieName] ?? body?.RefreshToken;
        await auth.LogoutAsync(token, ct);
        DeleteRefreshCookie();
        return NoContent();
    }

    private ActionResult<AuthResponse> Respond(Result<AuthResult> result)
    {
        if (!result.IsSuccess)
        {
            return result.Error!.ToActionResult();
        }

        var value = result.Value;
        string? bodyRefreshToken = null;

        if (value.Platform == DevicePlatform.Web)
        {
            // Web: Refresh Token nur im HttpOnly-Cookie, nie im Body (ADR-001).
            Response.Cookies.Append(_cookie.CookieName, value.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = _cookie.CookieSecure,
                SameSite = SameSiteMode.Strict,
                Path = _cookie.CookiePath,
                Expires = new DateTimeOffset(DateTime.SpecifyKind(value.RefreshTokenExpiresAt, DateTimeKind.Utc)),
                IsEssential = true,
            });
        }
        else
        {
            bodyRefreshToken = value.RefreshToken;
        }

        Response.Headers.CacheControl = "no-store";
        return new AuthResponse(value.AccessToken, value.AccessTokenExpiresInSeconds, value.User, value.DeviceId,
            bodyRefreshToken);
    }

    private void DeleteRefreshCookie() =>
        Response.Cookies.Delete(_cookie.CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = _cookie.CookieSecure,
            SameSite = SameSiteMode.Strict,
            Path = _cookie.CookiePath,
        });
}
