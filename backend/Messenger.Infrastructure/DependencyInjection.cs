using Messenger.Application.Auth;
using Messenger.Application.Catalog;
using Messenger.Application.Common;
using Messenger.Application.Mail;
using Messenger.Infrastructure.Mail;
using Messenger.Application.Groups;
using Messenger.Application.Matching;
using Messenger.Application.Search;
using Messenger.Infrastructure.Search;
using Messenger.Application.Media;
using Messenger.Infrastructure.Media;
using Messenger.Application.Messaging;
using Messenger.Infrastructure.Messaging;
using Messenger.Application.Profiles;
using Messenger.Application.Push;
using Messenger.Infrastructure.Push;
using Messenger.Application.Safety;
using Messenger.Infrastructure.Safety;
using Messenger.Domain.Matching.Engine;
using Messenger.Infrastructure.Auth;
using Messenger.Infrastructure.Catalog;
using Messenger.Infrastructure.Groups;
using Messenger.Infrastructure.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Profiles;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Messenger.Infrastructure;

public static class DependencyInjection
{
    public const string MatchingSection = "Matching";
    public const string ConnectionName = "Postgres";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.SigningKey.Length >= 32,
                "Jwt:SigningKey muss mindestens 32 Zeichen lang sein (per Umgebungsvariable Jwt__SigningKey setzen).")
            .ValidateOnStart();

        // Das Passwort gehört nie ins Repository: lokal in die Benutzergeheimnisse (dotnet user-secrets), im Betrieb in die
        // Umgebungsvariable ConnectionStrings__Postgres (ADR-008).
        var connectionString = configuration.GetConnectionString(ConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Die Datenbankverbindung fehlt. Setze ConnectionStrings:{ConnectionName} (lokal: dotnet user-secrets set \"ConnectionStrings:{ConnectionName}\" \"Host=localhost;Database=weeoo;Username=postgres;Password=…\", im Betrieb: Umgebungsvariable ConnectionStrings__{ConnectionName}).");
        }

        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));

        services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.Password.RequiredLength = AuthPolicy.PasswordMinLength;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireNonAlphanumeric = false;
                o.User.RequireUniqueEmail = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            // Anbieter für Bestätigungs- und Reset-Links (E-Mail-Bestätigung, Passwort zurücksetzen, ADR-010).
            .AddDefaultTokenProviders()
            .AddTokenProvider<ResetPasswordTokenProvider>(ResetPasswordTokenProvider.ProviderName);

        services.Configure<AccountOptions>(configuration.GetSection(AccountOptions.SectionName));
        var account = configuration.GetSection(AccountOptions.SectionName).Get<AccountOptions>() ?? new AccountOptions();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(account.ConfirmationTokenHours));
        services.Configure<ResetPasswordTokenProviderOptions>(o =>
        {
            o.Name = ResetPasswordTokenProvider.ProviderName;
            o.TokenLifespan = TimeSpan.FromMinutes(account.ResetTokenMinutes);
        });
        services.Configure<IdentityOptions>(o => o.Tokens.PasswordResetTokenProvider = ResetPasswordTokenProvider.ProviderName);
        services.AddScoped<IEmailSender, LocalEmailSender>();

        services.AddSingleton<TimeProvider>(new MicrosecondTimeProvider());
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IDeviceService, DeviceService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ISettingsService, SettingsService>();

        services.Configure<PushOptions>(configuration.GetSection(PushOptions.SectionName));
        services.AddSingleton<PushQueue>();
        services.AddSingleton<IPushQueue>(sp => sp.GetRequiredService<PushQueue>());
        services.TryAddSingleton<IPushSender, WebPushSender>();
        // Ohne Anfrage (Hintergrundjobs, Tests ohne Host) gilt Deutsch. Die API ersetzt das durch die Sprache der Anfrage.
        services.TryAddScoped<IRequestLanguage, DefaultRequestLanguage>();
        services.AddHostedService<PushDeliveryService>();
        services.AddScoped<IPushService, PushService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IMatchingProfileService, MatchingProfileService>();
        services.AddScoped<DevelopmentSeeder>();

        AddMatching(services, configuration);
        return services;
    }

    /// <summary>
    /// Matching-Engine, Lauf und Hintergrundjob. Engine-Werte (Mindestgröße, Gewichte, Schwellen) und Job-Werte
    /// (Intervall, Ein/Aus) kommen aus demselben Konfigurationsabschnitt „Matching“ (ADR-003).
    /// </summary>
    private static void AddMatching(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(MatchingSection);
        services.AddOptions<MatchingOptions>().Bind(section)
            .Validate(o => o.MinGroupSize >= 2, "Matching:MinGroupSize muss mindestens 2 sein.")
            .Validate(o => o.MinAssignmentScore is >= 0 and <= 1, "Matching:MinAssignmentScore muss zwischen 0 und 1 liegen.")
            .ValidateOnStart();
        services.AddOptions<MatchingJobOptions>().Bind(section)
            .Validate(o => o.RunIntervalSeconds >= 1, "Matching:RunIntervalSeconds muss mindestens 1 sein.")
            .ValidateOnStart();

        // Singleton, weil der Zeitpunkt des letzten Laufs über alle Anfragen hinweg gelten soll.
        services.AddSingleton<IMatchingRunState, MatchingRunState>();
        services.AddScoped<IMatchingRunService, MatchingRunService>();
        services.AddScoped<IMatchingStatusService, MatchingStatusService>();
        services.AddScoped<IGroupQueryService, GroupQueryService>();
        services.AddScoped<IGroupAuthorizer, GroupAuthorizer>();
        services.AddScoped<IGroupCommandService, GroupCommandService>();
        services.AddScoped<IUserSafetyService, UserSafetyService>();
        services.AddScoped<IModerationService, ModerationService>();
        services.AddScoped<IConversationAuthorizer, ConversationAuthorizer>();
        services.AddScoped<IConversationProvisioner, ConversationProvisioner>();
        services.AddScoped<IMessageService, MessageService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddOptions<MediaOptions>().Bind(configuration.GetSection(MediaOptions.SectionName))
            .Validate(o => o.MaxBytes is >= 1024 and <= 100L * 1024 * 1024, "Media:MaxBytes muss zwischen 1 KB und 100 MB liegen.")
            .Validate(o => o.ThumbnailPixels is >= 32 and <= 4096, "Media:ThumbnailPixels muss zwischen 32 und 4096 liegen.")
            .ValidateOnStart();
        services.AddSingleton<IMediaStorage, FileSystemMediaStorage>();
        services.AddSingleton<IMediaProcessor, MediaProcessor>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IChatEvents, ChatEvents>();

        services.AddOptions<MessagingOptions>().Bind(configuration.GetSection(MessagingOptions.SectionName))
            .Validate(o => o.EditWindowMinutes >= 1, "Messaging:EditWindowMinutes muss mindestens 1 sein.")
            .ValidateOnStart();
        services.AddOptions<GroupActivityOptions>().Bind(configuration.GetSection(GroupActivityOptions.SectionName))
            .Validate(o => o.InactiveAfterDays >= 1, "Groups:InactiveAfterDays muss mindestens 1 sein.")
            .Validate(o => o.CheckIntervalSeconds >= 1, "Groups:CheckIntervalSeconds muss mindestens 1 sein.")
            .ValidateOnStart();
        services.AddScoped<IGroupActivityService, GroupActivityService>();
        services.AddHostedService<GroupActivityBackgroundService>();
        // Ohne Echtzeitweg passiert nichts. Die Api ersetzt das durch SignalR.
        services.AddSingleton<IRealtimeSender, NullRealtimeSender>();
        services.AddHostedService<MatchingBackgroundService>();
    }
}
