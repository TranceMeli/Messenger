using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Infrastructure;

/// <summary>Fängt unerwartete Fehler ab. Loggt nur den Fehlertyp und die Request-ID, nie Header, Cookies oder Bodies.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        logger.LogError(exception, "Unbehandelter Fehler bei {Method} {Path} (TraceId {TraceId})",
            context.Request.Method, context.Request.Path, context.TraceIdentifier);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = ServerTexts.Translate(
                "Es ist ein unerwarteter Fehler aufgetreten.",
                ServerTexts.LanguageOf(context.Request.Headers.AcceptLanguage.ToString())),
            Extensions = { ["traceId"] = context.TraceIdentifier },
        }, ct);
        return true;
    }
}
