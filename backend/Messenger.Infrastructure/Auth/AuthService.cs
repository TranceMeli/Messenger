using Messenger.Application.Auth;
using Messenger.Application.Auth.Dtos;
using System.Text;
using Messenger.Application.Common;
using Messenger.Application.Mail;
using Messenger.Infrastructure.Mail;
using Microsoft.AspNetCore.WebUtilities;
using Messenger.Domain.Users;
using Messenger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Auth;

public sealed class AuthService(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    ITokenService tokens,
    IOptions<JwtOptions> options,
    IOptions<AccountOptions> account,
    IEmailSender mail,
    IRequestLanguage language,
    TimeProvider time) : IAuthService
{
    private readonly JwtOptions _options = options.Value;
    private readonly AccountOptions _account = account.Value;

    private static readonly Error InvalidLink =
        new(ErrorCode.Validation, "Der Link ist ungültig oder abgelaufen. Fordere bitte einen neuen an.");

    private static readonly Error InvalidCredentials =
        new(ErrorCode.InvalidCredentials, "E-Mail oder Passwort ist falsch.");

    private static readonly Error InvalidSession =
        new(ErrorCode.Unauthorized, "Die Sitzung ist ungültig oder abgelaufen. Bitte melde dich neu an.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result<RegisterOutcome>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();

        if (await users.FindByEmailAsync(email) is not null)
        {
            return new Error(ErrorCode.Conflict, "Diese E-Mail-Adresse ist bereits registriert.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Ohne Bestätigungspflicht (Tests, besondere Umgebungen) gilt die Adresse sofort als bestätigt.
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            CreatedAt = Now,
            EmailConfirmed = !_account.RequireEmailConfirmation,
        };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            var details = new Dictionary<string, string[]>
            {
                ["password"] = created.Errors.Select(e => e.Description).ToArray(),
            };
            return new Error(ErrorCode.Validation, "Die Registrierung ist nicht möglich.", details);
        }

        db.UserProfiles.Add(new UserProfile
        {
            UserId = user.Id,
            DisplayName = request.DisplayName.Trim(),
            CreatedAt = Now,
            UpdatedAt = Now,
        });

        if (_account.RequireEmailConfirmation)
        {
            // Noch keine Sitzung: Erst die Bestätigung über den Link aus der Mail, dann die Anmeldung.
            await db.SaveChangesAsync(ct);
            await SendConfirmationAsync(user, request.DisplayName.Trim(), ct);
            await tx.CommitAsync(ct);
            return new RegisterOutcome(null, email);
        }

        var device = NewDevice(user.Id, request.Platform, request.DeviceIdentifier, request.DeviceName);
        db.Devices.Add(device);
        await db.SaveChangesAsync(ct);

        var issued = await IssueAsync(user, request.DisplayName.Trim(), device, ct);
        await tx.CommitAsync(ct);
        return issued.IsSuccess ? new RegisterOutcome(issued.Value, email) : issued.Error!;
    }

    public async Task<Result<AuthResult>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return InvalidCredentials;
        }

        if (await users.IsLockedOutAsync(user))
        {
            return new Error(ErrorCode.LockedOut,
                "Zu viele Fehlversuche. Das Konto ist vorübergehend gesperrt. Bitte versuche es später erneut.");
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return InvalidCredentials;
        }

        await users.ResetAccessFailedCountAsync(user);

        // Erst nach dem Passwort: Wer es nicht kennt, erfährt nicht, ob die Adresse unbestätigt ist.
        if (_account.RequireEmailConfirmation && !user.EmailConfirmed)
        {
            return new Error(ErrorCode.EmailNotConfirmed,
                "Bitte bestätige zuerst deine E-Mail-Adresse. Den Link findest du in deinem Postfach.");
        }

        var device = await db.Devices.FirstOrDefaultAsync(d =>
            d.UserId == user.Id
            && d.DeviceIdentifier == request.DeviceIdentifier
            && d.Platform == request.Platform
            && d.RevokedAt == null, ct);

        if (device is null)
        {
            device = NewDevice(user.Id, request.Platform, request.DeviceIdentifier, request.DeviceName);
            db.Devices.Add(device);
        }
        else
        {
            device.LastSeenAt = Now;
            if (!string.IsNullOrWhiteSpace(request.DeviceName))
            {
                device.Name = request.DeviceName.Trim();
            }

            // Ein neuer Login auf demselben Gerät ersetzt die alte Sitzung.
            await RevokeTokensAsync(device.Id, ct);
        }

        await db.SaveChangesAsync(ct);

        var displayName = await db.UserProfiles
            .Where(p => p.UserId == user.Id).Select(p => p.DisplayName).FirstOrDefaultAsync(ct) ?? user.Email!;

        return await IssueAsync(user, displayName, device, ct);
    }

    public async Task<Result<AuthResult>> RefreshAsync(string refreshToken, bool viaCookie, CancellationToken ct)
    {
        var hash = tokens.HashRefreshToken(refreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null)
        {
            return InvalidSession;
        }

        var device = await db.Devices.FirstAsync(d => d.Id == token.DeviceId, ct);
        if (device.IsRevoked || token.RevokedAt is not null)
        {
            return InvalidSession;
        }

        // Web-Geräte dürfen nur per Cookie, native Geräte nur per Body refreshen (ADR-001).
        if (device.UsesCookieTransport != viaCookie)
        {
            return InvalidSession;
        }

        var now = Now;

        if (token.UsedAt is not null)
        {
            var withinGrace = now - token.UsedAt.Value <= TimeSpan.FromSeconds(_options.RefreshReuseGraceSeconds);
            if (!withinGrace)
            {
                // Wiederverwendung eines alten Tokens: Verdacht auf Diebstahl, Gerät komplett widerrufen.
                await RevokeDeviceAsync(device, ct);
            }

            return InvalidSession;
        }

        if (token.IsExpired(now))
        {
            return InvalidSession;
        }

        var user = await users.FindByIdAsync(token.UserId.ToString());
        if (user is null || await users.IsLockedOutAsync(user))
        {
            return InvalidSession;
        }

        token.UsedAt = now;
        device.LastSeenAt = now;

        var displayName = await db.UserProfiles
            .Where(p => p.UserId == user.Id).Select(p => p.DisplayName).FirstOrDefaultAsync(ct) ?? user.Email!;

        var result = await IssueAsync(user, displayName, device, ct, replaced: token);
        return result;
    }

    public async Task<Result> LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return Result.Success();
        }

        var hash = tokens.HashRefreshToken(refreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null)
        {
            return Result.Success();
        }

        var device = await db.Devices.FirstAsync(d => d.Id == token.DeviceId, ct);
        await RevokeDeviceAsync(device, ct);
        return Result.Success();
    }

    public async Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || Decode(token) is not { } plain)
        {
            return Result.Failure(InvalidLink);
        }

        var result = await users.ConfirmEmailAsync(user, plain);
        if (!result.Succeeded)
        {
            return Result.Failure(InvalidLink);
        }

        // Der Link gilt nur einmal: Der neue Sicherheitsstempel macht ihn (und andere offene Links) ungültig.
        await users.UpdateSecurityStampAsync(user);
        return Result.Success();
    }

    public async Task<Result> ResendConfirmationAsync(string email, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is not null && !user.EmailConfirmed)
        {
            await SendConfirmationAsync(user, await NameOfAsync(user, ct), ct);
        }

        return Result.Success();
    }

    public async Task<Result> ForgotPasswordAsync(string email, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is not null)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var link = Link("/reset-password", user.Id, token);
            await mail.SendAsync(
                AccountMails.PasswordReset(user.Email!, await NameOfAsync(user, ct), link, _account.ResetTokenMinutes, language.Code), ct);
        }

        return Result.Success();
    }

    public async Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || Decode(token) is not { } plain)
        {
            return Result.Failure(InvalidLink);
        }

        var result = await users.ResetPasswordAsync(user, plain, newPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
            {
                return Result.Failure(InvalidLink);
            }

            return Result.Failure(new Error(ErrorCode.Validation, "Die Registrierung ist nicht möglich.",
                new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(e => e.Description).ToArray() }));
        }

        // Der Link kam per Mail: Wer ihn benutzt, besitzt die Adresse. Eine Sperre nach Fehlversuchen endet, und alle
        // bisherigen Sitzungen enden, falls jemand anderes das alte Passwort kannte.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        var devices = await db.Devices.Where(d => d.UserId == user.Id && d.RevokedAt == null).ToListAsync(ct);
        foreach (var device in devices)
        {
            await RevokeDeviceAsync(device, ct);
        }

        return Result.Success();
    }

    private async Task SendConfirmationAsync(ApplicationUser user, string name, CancellationToken ct)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = Link("/confirm-email", user.Id, token);
        await mail.SendAsync(AccountMails.Confirmation(user.Email!, name, link, _account.ConfirmationTokenHours, language.Code), ct);
    }

    private string Link(string path, Guid userId, string token) =>
        $"{_account.PublicUrl.TrimEnd('/')}{path}?userId={userId}&token={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";

    private static string? Decode(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task<string> NameOfAsync(ApplicationUser user, CancellationToken ct) =>
        await db.UserProfiles.Where(p => p.UserId == user.Id).Select(p => p.DisplayName).FirstOrDefaultAsync(ct) ?? user.Email!;

    /// <summary>Wer in der Konfiguration als Moderation der App steht, bekommt die Rolle beim Anmelden (ADR-010).</summary>
    private async Task SyncModeratorAsync(ApplicationUser user)
    {
        var listed = _account.AppModeratorEmails.Any(e => string.Equals(e.Trim(), user.Email, StringComparison.OrdinalIgnoreCase));
        if (listed && user.EmailConfirmed && !user.IsAppModerator)
        {
            user.IsAppModerator = true;
            await users.UpdateAsync(user);
        }
    }

    private Device NewDevice(Guid userId, DevicePlatform platform, string identifier, string? name) => new()
    {
        UserId = userId,
        Platform = platform,
        DeviceIdentifier = identifier,
        Name = string.IsNullOrWhiteSpace(name) ? DefaultDeviceName(platform) : name.Trim(),
        CreatedAt = Now,
        LastSeenAt = Now,
    };

    private static string DefaultDeviceName(DevicePlatform platform) => platform switch
    {
        DevicePlatform.Web => "Browser",
        DevicePlatform.Desktop => "Desktop",
        DevicePlatform.Android => "Android",
        DevicePlatform.Ios => "iOS",
        _ => "Gerät",
    };

    private async Task<Result<AuthResult>> IssueAsync(
        ApplicationUser user, string displayName, Device device, CancellationToken ct, RefreshToken? replaced = null)
    {
        await SyncModeratorAsync(user);
        var (accessToken, expiresIn) = tokens.CreateAccessToken(user.Id, user.Email!, device.Id);
        var (refreshPlain, refreshHash) = tokens.CreateRefreshToken();

        var refresh = new RefreshToken
        {
            UserId = user.Id,
            DeviceId = device.Id,
            TokenHash = refreshHash,
            CreatedAt = Now,
            ExpiresAt = Now.AddDays(_options.RefreshTokenDays),
        };
        db.RefreshTokens.Add(refresh);

        if (replaced is not null)
        {
            replaced.ReplacedByTokenId = refresh.Id;
        }

        await db.SaveChangesAsync(ct);

        return new AuthResult(
            accessToken,
            expiresIn,
            refreshPlain,
            refresh.ExpiresAt,
            new UserDto(user.Id, user.Email!, displayName, user.IsAppModerator),
            device.Id,
            device.Platform);
    }

    private async Task RevokeDeviceAsync(Device device, CancellationToken ct)
    {
        device.RevokedAt ??= Now;
        await db.SaveChangesAsync(ct);
        await RevokeTokensAsync(device.Id, ct);
        // Ein abgemeldetes Gerät bekommt keine Mitteilungen mehr.
        await db.PushSubscriptions.Where(s => s.DeviceId == device.Id).ExecuteDeleteAsync(ct);
    }

    private async Task RevokeTokensAsync(Guid deviceId, CancellationToken ct)
    {
        var now = Now;
        await db.RefreshTokens
            .Where(t => t.DeviceId == deviceId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }
}
