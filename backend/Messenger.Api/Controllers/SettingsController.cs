using Messenger.Api.Infrastructure;
using Messenger.Application.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

/// <summary>Persönliche Datenschutz-Einstellungen. Jeder sieht und ändert nur die eigenen.</summary>
[ApiController]
[Authorize]
[Route("api/settings")]
public class SettingsController(ISettingsService settings) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SettingsDto>> Get(CancellationToken ct) =>
        Ok(await settings.GetAsync(this.GetUserId(), ct));

    [HttpPut]
    public async Task<ActionResult<SettingsDto>> Update(UpdateSettingsRequest request, CancellationToken ct)
    {
        var result = await settings.UpdateAsync(this.GetUserId(), request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
