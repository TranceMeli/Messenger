using Messenger.Api.Infrastructure;
using Messenger.Application.Safety;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class ModerationController(IModerationService moderation) : ControllerBase
{
    /// <summary>Meldungen der Gruppe. Nur für Moderatoren und Admins, für alle anderen 404 oder 403.</summary>
    [HttpGet("groups/{groupId:guid}/reports")]
    public async Task<ActionResult<IReadOnlyList<ReportDto>>> Reports(Guid groupId, CancellationToken ct)
    {
        var result = await moderation.ListReportsAsync(this.GetUserId(), groupId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Entscheidet eine Meldung: verwarnen, entfernen oder abweisen.</summary>
    [HttpPost("groups/{groupId:guid}/reports/{reportId:guid}/decision")]
    public async Task<IActionResult> Decide(Guid groupId, Guid reportId, DecideReportRequest request, CancellationToken ct)
    {
        var decision = Enum.Parse<ModerationDecision>(request.Action);
        var result = await moderation.DecideAsync(this.GetUserId(), groupId, reportId, decision, request.Note, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Ungelesene Moderationshinweise für den angemeldeten Nutzer. Ohne Melder, Text und interne Notiz.</summary>
    [HttpGet("notices")]
    public async Task<IReadOnlyList<ModerationNoticeDto>> Notices(CancellationToken ct) =>
        await moderation.ListNoticesAsync(this.GetUserId(), ct);

    [HttpPost("notices/{noticeId:guid}/acknowledge")]
    public async Task<IActionResult> Acknowledge(Guid noticeId, CancellationToken ct)
    {
        var result = await moderation.AcknowledgeNoticeAsync(this.GetUserId(), noticeId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
