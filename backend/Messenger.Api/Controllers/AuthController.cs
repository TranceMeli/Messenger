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

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct) =>
        Respond(await auth.RegisterAsync(request, ct));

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
