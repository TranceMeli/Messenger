using Messenger.Api.Infrastructure;
using Messenger.Application.Matching;
using Messenger.Application.Matching.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

/// <summary>Die Matching-Angaben des angemeldeten Nutzers. Jeder Nutzer sieht und ändert nur seine eigenen.</summary>
[ApiController]
[Authorize]
[Route("api/matching/me")]
public class MatchingController(IMatchingProfileService matching, IMatchingStatusService status) : ControllerBase
{
    [HttpGet]
    public async Task<MatchingProfileDto> Get(CancellationToken ct) =>
        await matching.GetAsync(this.GetUserId(), ct);

    /// <summary>Wo der Nutzer im Matching steht: Onboarding offen, wartet auf eine Gruppe oder schon in einer.</summary>
    [HttpGet("status")]
    public async Task<MatchingStatusDto> Status(CancellationToken ct) =>
        await status.GetAsync(this.GetUserId(), ct);

    [HttpPut("interests")]
    public async Task<ActionResult<MatchingProfileDto>> SetInterests(SetInterestsRequest request, CancellationToken ct) =>
        ToResult(await matching.SetInterestsAsync(this.GetUserId(), request, ct));

    [HttpPut("goals")]
    public async Task<ActionResult<MatchingProfileDto>> SetGoals(SetGoalsRequest request, CancellationToken ct) =>
        ToResult(await matching.SetGoalsAsync(this.GetUserId(), request, ct));

    [HttpPut("preferences")]
    public async Task<ActionResult<MatchingProfileDto>> UpdatePreferences(
        UpdatePreferencesRequest request, CancellationToken ct) =>
        ToResult(await matching.UpdatePreferencesAsync(this.GetUserId(), request, ct));

    [HttpPost("onboarding/complete")]
    public async Task<ActionResult<MatchingProfileDto>> CompleteOnboarding(CancellationToken ct) =>
        ToResult(await matching.CompleteOnboardingAsync(this.GetUserId(), ct));

    private ActionResult<MatchingProfileDto> ToResult(Application.Common.Result<MatchingProfileDto> result) =>
        result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
}
