using Messenger.Api.Infrastructure;
using Messenger.Application.Groups;
using Messenger.Application.Groups.Dtos;
using Messenger.Domain.Groups;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/groups")]
public class GroupsController(
    IGroupQueryService groups,
    IGroupAuthorizer authorizer,
    IGroupCommandService commands) : ControllerBase
{
    /// <summary>
    /// Verlässt die Gruppe endgültig. Sie wird dem Nutzer nicht erneut automatisch zugeordnet. Der Nutzer wartet danach,
    /// falls er in keiner anderen Gruppe ist, wieder auf eine passende Gruppe.
    /// </summary>
    [HttpPost("{groupId:guid}/leave")]
    public async Task<IActionResult> Leave(Guid groupId, CancellationToken ct)
    {
        var result = await commands.LeaveAsync(this.GetUserId(), groupId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Die Gruppe mit Mitgliedern. Von jedem Mitglied nur die freigegebenen Profilangaben.</summary>
    [HttpGet("{groupId:guid}")]
    public async Task<ActionResult<GroupDetailDto>> Detail(Guid groupId, CancellationToken ct)
    {
        var result = await groups.GetDetailAsync(this.GetUserId(), groupId, ct);
        return result.IsSuccess ? result.Value : result.Error!.ToActionResult();
    }

    /// <summary>Name und Beschreibung ändern (nur Admins).</summary>
    [HttpPut("{groupId:guid}")]
    public async Task<IActionResult> UpdateInfo(Guid groupId, UpdateGroupInfoRequest request, CancellationToken ct)
    {
        var result = await commands.UpdateInfoAsync(this.GetUserId(), groupId, request.Name, request.Description, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Moderator ernennen oder Rolle entziehen (nur Admins).</summary>
    [HttpPut("{groupId:guid}/members/{targetUserId:guid}/role")]
    public async Task<IActionResult> SetRole(Guid groupId, Guid targetUserId, SetMemberRoleRequest request, CancellationToken ct)
    {
        var role = Enum.Parse<GroupRole>(request.Role);
        var result = await commands.SetMemberRoleAsync(this.GetUserId(), groupId, targetUserId, role, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPut("{groupId:guid}/mute")]
    public async Task<IActionResult> Mute(Guid groupId, SetMutedRequest request, CancellationToken ct)
    {
        var result = await commands.SetMutedAsync(this.GetUserId(), groupId, request.Muted, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>
    /// Rolle und Rechte des Nutzers in der Gruppe. Für Nicht-Mitglieder antwortet die API mit 404,
    /// damit niemand herausfinden kann, ob es eine bestimmte Gruppe gibt.
    /// </summary>
    [HttpGet("{groupId:guid}/permissions")]
    public async Task<ActionResult<GroupPermissionsDto>> Permissions(Guid groupId, CancellationToken ct)
    {
        var access = await authorizer.GetAccessAsync(this.GetUserId(), groupId, ct);
        if (access is null)
        {
            return NotFound();
        }

        return new GroupPermissionsDto(
            access.GroupId, access.Role.ToString(), access.Permissions.Select(p => p.ToString()).ToList());
    }

    /// <summary>Die aktiven Gruppen des angemeldeten Nutzers samt den Gründen der Zuordnung.</summary>
    [HttpGet("mine")]
    public async Task<IReadOnlyList<GroupSummaryDto>> Mine(CancellationToken ct) =>
        await groups.GetMineAsync(this.GetUserId(), ct);
}
