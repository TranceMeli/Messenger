using Messenger.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Auth;

/// <summary>Token-Anbieter für „Passwort zurücksetzen“ mit eigener, kurzer Gültigkeit. Ein Link gilt nur einmal (Sicherheitsstempel).</summary>
public sealed class ResetPasswordTokenProvider(
    IDataProtectionProvider protection,
    IOptions<ResetPasswordTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection, options, logger)
{
    public const string ProviderName = "ResetPassword";
}
