using System.Reflection;
using Messenger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api")]
public class SystemController(AppDbContext db, IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("health")]
    public async Task<IActionResult> Health(CancellationToken ct)
    {
        var database = await db.Database.CanConnectAsync(ct);
        var body = new { status = database ? "ok" : "degraded", database = database ? "ok" : "unreachable" };
        return database ? Ok(body) : StatusCode(StatusCodes.Status503ServiceUnavailable, body);
    }

    [HttpGet("version")]
    public IActionResult Version() => Ok(new
    {
        name = "WeeOo API",
        version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0",
        environment = env.EnvironmentName,
    });
}
