using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Messenger.Api.Infrastructure;
using Messenger.Application.Auth.Validators;
using Messenger.Application.Common;
using Messenger.Infrastructure;
using Messenger.Infrastructure.Auth;
using Messenger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var authCookie = builder.Configuration.GetSection(AuthCookieOptions.SectionName).Get<AuthCookieOptions>()
                 ?? new AuthCookieOptions();
builder.Services.Configure<AuthCookieOptions>(builder.Configuration.GetSection(AuthCookieOptions.SectionName));
builder.Services.Configure<RateLimitOptions>(builder.Configuration.GetSection(RateLimitOptions.SectionName));

// --- Anwendungsschichten ---------------------------------------------------------------------
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();

// --- MVC, Validierung, Fehlerbehandlung ------------------------------------------------------
// Sprache der Antworten: Der Client schickt sie als Accept-Language, Fehlertexte werden am Rand übersetzt.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestLanguage, RequestLanguage>();
builder.Services.AddControllers(o =>
{
    o.Filters.Add<ValidationFilter>();
    o.Filters.Add<LocalizeProblemsFilter>();
})
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<ApiBehaviorOptions>(o => o.SuppressModelStateInvalidFilter = false);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

// --- Authentifizierung (JWT Bearer) ----------------------------------------------------------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        var o = jwt.Value;
        bearer.MapInboundClaims = false;
        // WebSockets können keinen Authorization-Header senden. Für den Hub kommt das Token deshalb als Query-Parameter.
        bearer.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            },
        };
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = o.Issuer,
            ValidateAudience = true,
            ValidAudience = o.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
        };
    });
builder.Services.AddAuthorization();

// --- Echtzeit (SignalR) ----------------------------------------------------------------------
builder.Services.AddSignalR();
builder.Services.AddSingleton<Microsoft.AspNetCore.SignalR.IUserIdProvider, Messenger.Api.Hubs.UserIdProvider>();
// Ersetzt den leeren Sender der Infrastruktur (Registrierung danach gewinnt).
builder.Services.AddSingleton<Messenger.Application.Messaging.IRealtimeSender, Messenger.Api.Hubs.SignalRRealtimeSender>();

// --- CORS (nur explizit erlaubte Web-Origins, mit Credentials für den Refresh-Cookie) --------
builder.Services.AddCors(o => o.AddPolicy("web", p =>
{
    if (authCookie.AllowedOrigins.Length > 0)
    {
        p.WithOrigins(authCookie.AllowedOrigins)
            .AllowCredentials()
            .WithHeaders("Authorization", "Content-Type", RequireCsrfProtectionAttribute.HeaderName, "x-requested-with", "x-signalr-user-agent")
            .WithMethods("GET", "POST", "PUT", "DELETE");
    }
}));

// --- Rate Limiting (pro IP) ------------------------------------------------------------------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", context =>
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.AuthPermitLimit,
                Window = TimeSpan.FromSeconds(limits.AuthWindowSeconds),
                QueueLimit = 0,
            });
    });
});

// Meldungen und Nachrichten werden pro angemeldetem Nutzer gezählt, nicht pro IP: Mehrere Menschen hinter einer Adresse
// blockieren sich nicht gegenseitig.
static string UserKey(HttpContext context) =>
    context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
    ?? context.User.FindFirst("sub")?.Value
    ?? context.Connection.RemoteIpAddress?.ToString()
    ?? "unknown";

builder.Services.AddRateLimiter(o =>
{
    o.AddPolicy("reports", context =>
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(UserKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limits.ReportPermitLimit,
            Window = TimeSpan.FromSeconds(limits.ReportWindowSeconds),
            QueueLimit = 0,
        });
    });
    o.AddPolicy("search", context =>
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(UserKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limits.SearchPermitLimit,
            Window = TimeSpan.FromSeconds(limits.SearchWindowSeconds),
            QueueLimit = 0,
        });
    });
    o.AddPolicy("suggestions", context =>
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(UserKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limits.SuggestionPermitLimit,
            Window = TimeSpan.FromSeconds(limits.SuggestionWindowSeconds),
            QueueLimit = 0,
        });
    });
    o.AddPolicy("messages", context =>
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(UserKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limits.MessagePermitLimit,
            Window = TimeSpan.FromSeconds(limits.MessageWindowSeconds),
            QueueLimit = 0,
        });
    });
});

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// Testkonten gibt es ausschließlich in der Entwicklungsumgebung.
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Seed:Enabled"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync();
}

app.UseExceptionHandler();

if (app.Configuration.GetValue("Https:RedirectEnabled", true))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseCors("web");
// Nach der Authentifizierung, damit Begrenzungen pro Nutzer (Meldungen) den Nutzer kennen.
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
// Der Token gilt 15 Minuten. Danach schließt der Server die Verbindung, und der Client verbindet sich mit einem frischen Token neu.
app.MapHub<Messenger.Api.Hubs.ChatHub>("/hubs/chat", options => options.CloseOnAuthenticationExpiration = true);

app.Run();

// Für WebApplicationFactory in den Integrationstests.
public partial class Program;
