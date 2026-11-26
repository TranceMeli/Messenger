using Messenger.Api.Infrastructure;
using Messenger.Application.Catalog;
using Messenger.Application.Catalog.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/catalog")]
public class CatalogController(ICatalogService catalog) : ControllerBase
{
    [HttpGet("interests")]
    public async Task<IReadOnlyList<InterestCategoryDto>> Interests(CancellationToken ct) =>
        await catalog.GetInterestsAsync(ct);

    [HttpGet("goals")]
    public async Task<IReadOnlyList<GoalDto>> Goals(CancellationToken ct) =>
        await catalog.GetGoalsAsync(ct);

    /// <summary>Die eigenen Vorschläge, die noch geprüft werden. Andere sehen sie nicht.</summary>
    [HttpGet("interests/suggestions")]
    public async Task<IReadOnlyList<SuggestedInterestDto>> MySuggestions(CancellationToken ct) =>
        await catalog.GetMySuggestionsAsync(this.GetUserId(), ct);

    /// <summary>Schlägt ein Interesse vor. Begrenzt pro Nutzer, damit niemand den Katalog zumüllt.</summary>
    [HttpPost("interests/suggestions")]
    [EnableRateLimiting("suggestions")]
    public async Task<ActionResult<SuggestInterestResultDto>> Suggest(SuggestInterestRequest request, CancellationToken ct)
    {
        var result = await catalog.SuggestInterestAsync(this.GetUserId(), request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
