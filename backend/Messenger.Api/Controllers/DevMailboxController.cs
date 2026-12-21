using Messenger.Infrastructure.Auth;
using Messenger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Messenger.Api.Controllers;

public sealed record LocalMailDto(Guid Id, string To, string Subject, string Body, string Kind, DateTime CreatedAt);

/// <summary>
/// Das lokale Postfach (ADR-010): Es gibt keinen Mailserver, also liegen alle „verschickten“ Mails hier und lassen sich
/// lesen. Offen und ohne Anmeldung, denn wer eine Bestätigung braucht, kann noch nicht angemeldet sein. Deshalb nur
/// auf ausdrücklichen Wunsch (<c>Account:LocalMailboxEnabled</c>) und nie in Produktion: Wer es erreicht, könnte jedes
/// Konto übernehmen. Ist es aus, gibt es den Endpunkt nicht (404).
/// </summary>
[ApiController]
[Route("api/dev/mailbox")]
public class DevMailboxController(AppDbContext db, IOptions<AccountOptions> options, IWebHostEnvironment environment) : ControllerBase
{
    private bool Enabled => options.Value.LocalMailboxEnabled && !environment.IsProduction();

    /// <summary>Die neuesten Mails, optional nur an eine Adresse.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LocalMailDto>>> List([FromQuery] string? to, CancellationToken ct)
    {
        if (!Enabled)
        {
            return NotFound();
        }

        var query = db.LocalMails.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(to))
        {
            var address = to.Trim();
            query = query.Where(m => m.To == address);
        }

        var mails = await query.OrderByDescending(m => m.CreatedAt).Take(50).ToListAsync(ct);
        return mails.Select(m => new LocalMailDto(m.Id, m.To, m.Subject, m.Body, m.Kind, m.CreatedAt)).ToList();
    }

    /// <summary>Leert das Postfach.</summary>
    [HttpDelete]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        if (!Enabled)
        {
            return NotFound();
        }

        await db.LocalMails.ExecuteDeleteAsync(ct);
        return NoContent();
    }
}
