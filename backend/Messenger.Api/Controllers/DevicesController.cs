using Messenger.Api.Infrastructure;
using Messenger.Application.Auth;
using Messenger.Application.Auth.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/devices")]
public class DevicesController(IDeviceService devices) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<DeviceDto>> List(CancellationToken ct) =>
        await devices.ListAsync(this.GetUserId(), this.GetDeviceId(), ct);

    [HttpDelete("{deviceId:guid}")]
    public async Task<IActionResult> Revoke(Guid deviceId, CancellationToken ct)
    {
        var result = await devices.RevokeAsync(this.GetUserId(), deviceId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Meldet alle anderen Geräte ab. Das aktuelle Gerät bleibt angemeldet.</summary>
    [HttpPost("revoke-others")]
    public async Task<IActionResult> RevokeOthers(CancellationToken ct)
    {
        if (this.GetDeviceId() is not { } current)
        {
            return BadRequest();
        }

        var result = await devices.RevokeOthersAsync(this.GetUserId(), current, ct);
        return result.IsSuccess ? Ok(new { revoked = result.Value }) : result.Error!.ToActionResult();
    }
}
