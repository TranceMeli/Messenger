using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Messenger.Api.Infrastructure;

/// <summary>
/// CSRF-Schutz für Endpunkte, die den Refresh-Cookie verwenden (ADR-001).
/// Greift nur, wenn der Request den Cookie mitsendet. Prüft (1) Custom-Header und (2) die Origin.
/// Zusammen mit SameSite=Strict und dem eng gefassten Cookie-Pfad.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RequireCsrfProtectionAttribute : Attribute, IFilterFactory
{
    public const string HeaderName = "X-WeeOo-Csrf";

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) =>
        new CsrfFilter(serviceProvider.GetRequiredService<IOptions<AuthCookieOptions>>().Value);

    private sealed class CsrfFilter(AuthCookieOptions options) : IAsyncActionFilter
    {
        public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var request = context.HttpContext.Request;
            if (!request.Cookies.ContainsKey(options.CookieName))
            {
                return next();
            }

            if (!request.Headers.ContainsKey(HeaderName))
            {
                context.Result = Forbidden("CSRF-Header fehlt.");
                return Task.CompletedTask;
            }

            var origin = request.Headers.Origin.ToString();
            if (!string.IsNullOrEmpty(origin) && !IsAllowedOrigin(origin, request))
            {
                context.Result = Forbidden("Unzulässige Origin.");
                return Task.CompletedTask;
            }

            return next();
        }

        private bool IsAllowedOrigin(string origin, HttpRequest request)
        {
            if (options.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            var self = $"{request.Scheme}://{request.Host}";
            return string.Equals(origin, self, StringComparison.OrdinalIgnoreCase);
        }

        private static ObjectResult Forbidden(string title) => new(new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = title,
        })
        { StatusCode = StatusCodes.Status403Forbidden };
    }
}
