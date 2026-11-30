using Messenger.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Messenger.Api.Infrastructure;

/// <summary>Liest die Sprache der Anfrage aus <c>Accept-Language</c>.</summary>
public sealed class RequestLanguage(IHttpContextAccessor accessor) : IRequestLanguage
{
    public string Code => ServerTexts.LanguageOf(accessor.HttpContext?.Request.Headers.AcceptLanguage.ToString());
}

/// <summary>
/// Übersetzt die Texte aller Fehlerantworten (ProblemDetails) in die Sprache der Anfrage. Gilt für Fehler aus Diensten,
/// Validierung und Schutzfiltern gleichermaßen, weil alle am Ende hier vorbeikommen.
/// </summary>
public sealed class LocalizeProblemsFilter : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult { Value: ProblemDetails problem })
        {
            return;
        }

        var language = ServerTexts.LanguageOf(context.HttpContext.Request.Headers.AcceptLanguage.ToString());
        if (language == ServerTexts.German)
        {
            return;
        }

        Localize(problem, language);
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    public static void Localize(ProblemDetails problem, string language)
    {
        if (problem.Title is { } title)
        {
            problem.Title = ServerTexts.Translate(title, language);
        }

        if (problem.Detail is { } detail)
        {
            problem.Detail = ServerTexts.Translate(detail, language);
        }

        if (problem is ValidationProblemDetails validation)
        {
            foreach (var key in validation.Errors.Keys.ToList())
            {
                validation.Errors[key] = ServerTexts.Translate(validation.Errors[key], language);
            }
        }

        // Fehler aus Diensten tragen ihre Feldmeldungen als Erweiterung „errors“.
        if (problem.Extensions.TryGetValue("errors", out var extra) && extra is IReadOnlyDictionary<string, string[]> details)
        {
            problem.Extensions["errors"] = details.ToDictionary(
                kv => kv.Key, kv => ServerTexts.Translate(kv.Value, language));
        }
    }
}
