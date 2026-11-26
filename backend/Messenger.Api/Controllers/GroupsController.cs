using Messenger.Application.Groups;
using Messenger.Application.Groups.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/groups")]
public class GroupsController(IGroupQueryService groups) : ControllerBase
{
    /// <summary>Die aktiven Gruppen des angemeldeten Nutzers samt den Gründen der Zuordnung.</summary>
    [HttpGet("mine")]
    public async Task<IReadOnlyList<GroupSummaryDto>> Mine(CancellationToken ct) =>
        await groups.GetMineAsync(this.GetUserId(), ct);
}
