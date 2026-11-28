using Messenger.Api.Infrastructure;
using Messenger.Application.Push;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

/// <summary>Web Push (ADR-007). Ein Abonnement gehört zum Gerät, mit dem man angemeldet ist.</summary>
[ApiController]
[Authorize]
[Route("api/push")]
public class PushController(IPushService push) : ControllerBase
{
    /// <summary>Ob der Server Mitteilungen kann, und der öffentliche Schlüssel, mit dem der Browser sein Abonnement anlegt.</summary>
    [HttpGet("config")]
    public ActionResult<PushConfigDto> Config() => Ok(push.GetConfig());

    [HttpPut("subscription")]
    public async Task<IActionResult> Subscribe(SubscribePushRequest request, CancellationToken ct)
    {
        if (this.GetDeviceId() is not { } deviceId)
        {
            return Unauthorized();
        }

        var result = await push.SubscribeAsync(this.GetUserId(), deviceId, request, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    // POST statt DELETE: Die Adresse des Abonnements ist ein Geheimnis und gehört nicht in eine URL (Zugriffsprotokolle).
    [HttpPost("subscription/remove")]
    public async Task<IActionResult> Unsubscribe(UnsubscribePushRequest request, CancellationToken ct)
    {
        var result = await push.UnsubscribeAsync(this.GetUserId(), request.Endpoint, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("test")]
    public async Task<IActionResult> Test(CancellationToken ct)
    {
        if (this.GetDeviceId() is not { } deviceId)
        {
            return Unauthorized();
        }

        var result = await push.SendTestAsync(this.GetUserId(), deviceId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
