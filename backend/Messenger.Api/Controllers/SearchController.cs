using FluentValidation;
using Messenger.Api.Infrastructure;
using Messenger.Application.Search;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/search")]
public class SearchController(ISearchService search, IValidator<SearchQuery> validator) : ControllerBase
{
    /// <summary>
    /// Sucht in den Chats des Nutzers (Namen und Nachrichten). Nur Treffer, die er sehen darf. Begrenzt pro Nutzer, denn
    /// jede Suche belastet den Index.
    /// </summary>
    [HttpGet]
    [EnableRateLimiting("search")]
    public async Task<IActionResult> Get([FromQuery] string? q, [FromQuery] string type = "all", [FromQuery] int limit = SearchRules.DefaultLimit, CancellationToken ct = default)
    {
        var query = new SearchQuery(q, type, limit);
        var validation = await validator.ValidateAsync(query, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(
                validation.Errors.GroupBy(e => e.PropertyName.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())));
        }

        var result = await search.SearchAsync(this.GetUserId(), q!, type, limit, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
