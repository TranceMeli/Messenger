using System.Security.Claims;
using Messenger.Infrastructure.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

public static class ApiControllerExtensions
{
    /// <summary>Nutzer-ID aus dem Access Token (Claim "sub").</summary>
    public static Guid GetUserId(this ControllerBase controller) =>
        Guid.Parse(controller.User.FindFirstValue("sub")
                   ?? throw new InvalidOperationException("Token enthält keine Nutzer-ID."));

    /// <summary>Geräte-ID aus dem Access Token (Claim "did").</summary>
    public static Guid? GetDeviceId(this ControllerBase controller) =>
        Guid.TryParse(controller.User.FindFirstValue(AuthClaims.DeviceId), out var id) ? id : null;
}
