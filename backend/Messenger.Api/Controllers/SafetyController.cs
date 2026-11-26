using Messenger.Api.Infrastructure;
using Messenger.Application.Safety;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Safety;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class SafetyController(IUserSafetyService safety) : ControllerBase
{
    [HttpGet("blocks")]
    public async Task<IReadOnlyList<BlockedUserDto>> Blocked(CancellationToken ct) =>
        await safety.ListBlockedAsync(this.GetUserId(), ct);

    /// <summary>Blockiert eine Person aus einer gemeinsamen Gruppe. Das Matching trennt die beiden künftig.</summary>
    [HttpPut("blocks/{targetUserId:guid}")]
    public async Task<IActionResult> Block(Guid targetUserId, CancellationToken ct)
    {
        var result = await safety.BlockAsync(this.GetUserId(), targetUserId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpDelete("blocks/{targetUserId:guid}")]
    public async Task<IActionResult> Unblock(Guid targetUserId, CancellationToken ct)
    {
        var result = await safety.UnblockAsync(this.GetUserId(), targetUserId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Meldet ein Mitglied der Gruppe bei deren Moderation. Begrenzt pro Nutzer, gegen Missbrauch.</summary>
    [HttpPost("groups/{groupId:guid}/members/{targetUserId:guid}/report")]
    [EnableRateLimiting("reports")]
    public async Task<IActionResult> Report(Guid groupId, Guid targetUserId, ReportMemberRequest request, CancellationToken ct)
    {
        var reason = Enum.Parse<ReportReason>(request.Reason);
        var result = await safety.ReportAsync(this.GetUserId(), groupId, targetUserId, reason, request.Details, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>
    /// Meldet eine Nachricht (Gruppenchat oder privat). Der Text wird als Kopie gespeichert. Begrenzt pro Nutzer wie
    /// das Melden von Personen.
    /// </summary>
    [HttpPost("conversations/{conversationId:guid}/messages/{seq:long}/report")]
    [EnableRateLimiting("reports")]
    public async Task<IActionResult> ReportMessage(
        Guid conversationId, long seq, ReportMemberRequest request, CancellationToken ct)
    {
        var reason = Enum.Parse<ReportReason>(request.Reason);
        var result = await safety.ReportMessageAsync(this.GetUserId(), conversationId, seq, reason, request.Details, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
