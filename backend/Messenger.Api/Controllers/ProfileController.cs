using Messenger.Api.Infrastructure;
using Messenger.Application.Profiles;
using Messenger.Application.Profiles.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/profile")]
public class ProfileController(IProfileService profiles) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<ProfileDto>> GetMine(CancellationToken ct)
    {
        var result = await profiles.GetAsync(this.GetUserId(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("me")]
    public async Task<ActionResult<ProfileDto>> UpdateMine(UpdateProfileRequest request, CancellationToken ct)
    {
        var result = await profiles.UpdateAsync(this.GetUserId(), request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
