using Messenger.Domain.Matching;
using Messenger.Domain.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Messenger.Infrastructure.Persistence;

public class SeedAccount
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Schlüssel der Interessen (z. B. „zeichnen“). Mit mindestens einem Eintrag gilt das Onboarding als abgeschlossen.</summary>
    public List<string> Interests { get; set; } = [];

    /// <summary>Schlüssel der Gesprächsziele (z. B. „shared-projects“).</summary>
    public List<string> Goals { get; set; } = [];
}

/// <summary>
/// Legt in der lokalen Entwicklung Testkonten an (Konfiguration: Abschnitt "Seed").
/// Wird nur aus Program.cs aufgerufen, wenn die Umgebung Development ist und Seed:Enabled gesetzt ist.
/// Vorhandene Konten werden nie verändert.
/// Konten mit Interessen sind fertig eingerichtet und warten im Matching-Pool. So lässt sich die Gruppenbildung
/// lokal ausprobieren, sobald ein weiterer Nutzer passende Interessen wählt.
/// </summary>
public sealed class DevelopmentSeeder(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    IConfiguration configuration,
    TimeProvider time,
    ILogger<DevelopmentSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var accounts = configuration.GetSection("Seed:Accounts").Get<List<SeedAccount>>() ?? [];

        foreach (var account in accounts)
        {
            if (await users.FindByEmailAsync(account.Email) is not null)
            {
                continue;
            }

            var now = time.GetUtcNow().UtcDateTime;
            // Testkonten sind bestätigt: Sie sollen sich sofort anmelden lassen, ohne ins lokale Postfach zu müssen.
            var user = new ApplicationUser { UserName = account.Email, Email = account.Email, CreatedAt = now, EmailConfirmed = true };
            var result = await users.CreateAsync(user, account.Password);
            if (!result.Succeeded)
            {
                logger.LogWarning("Testkonto {Email} konnte nicht angelegt werden: {Errors}",
                    account.Email, string.Join("; ", result.Errors.Select(e => e.Code)));
                continue;
            }

            db.UserProfiles.Add(new UserProfile
            {
                UserId = user.Id,
                DisplayName = account.DisplayName,
                CreatedAt = now,
                UpdatedAt = now,
            });
            await db.SaveChangesAsync(ct);

            if (account.Interests.Count > 0)
            {
                await SeedMatchingProfileAsync(user.Id, account, now, ct);
            }

            logger.LogInformation("Testkonto {Email} angelegt.", account.Email);
        }
    }

    private async Task SeedMatchingProfileAsync(Guid userId, SeedAccount account, DateTime now, CancellationToken ct)
    {
        var interestIds = await db.Interests
            .Where(i => account.Interests.Contains(i.Key) && i.Status == InterestStatus.Approved)
            .Select(i => i.Id)
            .ToListAsync(ct);
        var goalIds = await db.ConversationGoals
            .Where(g => account.Goals.Contains(g.Key))
            .Select(g => g.Id)
            .ToListAsync(ct);

        if (interestIds.Count != account.Interests.Count)
        {
            logger.LogWarning("Testkonto {Email}: nicht alle Interessen sind im Katalog.", account.Email);
        }

        db.UserInterests.AddRange(interestIds.Select(id => new UserInterest { UserId = userId, InterestId = id, CreatedAt = now }));
        db.UserGoals.AddRange(goalIds.Select(id => new UserGoal { UserId = userId, GoalId = id, CreatedAt = now }));
        db.MatchingPreferences.Add(new MatchingPreference
        {
            UserId = userId,
            OnboardingCompletedAt = now,
            UpdatedAt = now,
        });
        await db.SaveChangesAsync(ct);
    }
}
