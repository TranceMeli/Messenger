using Messenger.Application.Catalog;
using Messenger.Application.Catalog.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
}
