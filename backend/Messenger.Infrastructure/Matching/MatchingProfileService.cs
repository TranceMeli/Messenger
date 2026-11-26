using Messenger.Application.Common;
using Messenger.Application.Matching;
using Messenger.Application.Matching.Dtos;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Matching;

public sealed class MatchingProfileService(AppDbContext db, TimeProvider time) : IMatchingProfileService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<MatchingProfileDto> GetAsync(Guid userId, CancellationToken ct)
    {
        var interestIds = await db.UserInterests
            .Where(u => u.UserId == userId).OrderBy(u => u.InterestId).Select(u => u.InterestId)
            .ToListAsync(ct);
        var goalIds = await db.UserGoals
            .Where(u => u.UserId == userId).OrderBy(u => u.GoalId).Select(u => u.GoalId)
            .ToListAsync(ct);
        var preference = await db.MatchingPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);

        // Wer noch nichts gespeichert hat, sieht die Vorgaben, ohne dass wir dafür eine Zeile anlegen.
        preference ??= new MatchingPreference { UserId = userId };

        return new MatchingProfileDto(interestIds, goalIds, ToDto(preference), preference.OnboardingCompletedAt is not null);
    }

    public async Task<Result<MatchingProfileDto>> SetInterestsAsync(
        Guid userId, SetInterestsRequest request, CancellationToken ct)
    {
        var wanted = request.InterestIds.Distinct().ToList();

        var available = await db.Interests
            .Where(i => wanted.Contains(i.Id) && i.Status == InterestStatus.Approved)
            .Select(i => i.Id)
            .ToListAsync(ct);
        if (available.Count != wanted.Count)
        {
            return Invalid("interestIds", "Mindestens ein Interesse ist unbekannt oder nicht verfügbar.");
        }

        var current = await db.UserInterests.Where(u => u.UserId == userId).ToListAsync(ct);
        db.UserInterests.RemoveRange(current.Where(u => !wanted.Contains(u.InterestId)));
        // Bestehende Zeilen bleiben unangetastet, damit ihr Auswahldatum erhalten bleibt.
        var existing = current.Select(u => u.InterestId).ToHashSet();
        db.UserInterests.AddRange(wanted
            .Where(id => !existing.Contains(id))
            .Select(id => new UserInterest { UserId = userId, InterestId = id, CreatedAt = Now }));
        await db.SaveChangesAsync(ct);

        return await GetAsync(userId, ct);
    }

    public async Task<Result<MatchingProfileDto>> SetGoalsAsync(Guid userId, SetGoalsRequest request, CancellationToken ct)
    {
        var wanted = request.GoalIds.Distinct().ToList();

        var known = await db.ConversationGoals.Where(g => wanted.Contains(g.Id)).Select(g => g.Id).ToListAsync(ct);
        if (known.Count != wanted.Count)
        {
            return Invalid("goalIds", "Mindestens ein Ziel ist unbekannt.");
        }

        var current = await db.UserGoals.Where(u => u.UserId == userId).ToListAsync(ct);
        db.UserGoals.RemoveRange(current.Where(u => !wanted.Contains(u.GoalId)));
        var existing = current.Select(u => u.GoalId).ToHashSet();
        db.UserGoals.AddRange(wanted
            .Where(id => !existing.Contains(id))
            .Select(id => new UserGoal { UserId = userId, GoalId = id, CreatedAt = Now }));
        await db.SaveChangesAsync(ct);

        return await GetAsync(userId, ct);
    }

    public async Task<Result<MatchingProfileDto>> UpdatePreferencesAsync(
        Guid userId, UpdatePreferencesRequest request, CancellationToken ct)
    {
        var preference = await GetOrCreatePreferenceAsync(userId, ct);

        preference.Mode = request.Mode;
        preference.GroupSize = request.GroupSize;
        preference.Openness = request.Openness;
        preference.Intensity = request.Intensity;
        preference.ActivityTimes = request.ActivityTimes.Aggregate(ActivityTimes.None, (all, t) => all | t);
        preference.AllowAssignments = request.AllowAssignments;
        preference.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);

        return await GetAsync(userId, ct);
    }

    public async Task<Result<MatchingProfileDto>> CompleteOnboardingAsync(Guid userId, CancellationToken ct)
    {
        var interestCount = await db.UserInterests.CountAsync(u => u.UserId == userId, ct);
        if (interestCount < MatchingPolicy.MinInterests)
        {
            return Invalid("interestIds", $"Bitte wähle zuerst mindestens {MatchingPolicy.MinInterests} Interessen.");
        }

        var preference = await GetOrCreatePreferenceAsync(userId, ct);
        // Das erste Abschlussdatum bleibt erhalten, ein erneuter Aufruf ändert nichts.
        preference.OnboardingCompletedAt ??= Now;
        preference.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);

        return await GetAsync(userId, ct);
    }

    private async Task<MatchingPreference> GetOrCreatePreferenceAsync(Guid userId, CancellationToken ct)
    {
        var preference = await db.MatchingPreferences.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (preference is null)
        {
            preference = new MatchingPreference { UserId = userId, UpdatedAt = Now };
            db.MatchingPreferences.Add(preference);
        }

        return preference;
    }

    private static PreferencesDto ToDto(MatchingPreference p) => new(
        p.Mode,
        p.GroupSize,
        p.Openness,
        p.Intensity,
        Enum.GetValues<ActivityTimes>().Where(t => t != ActivityTimes.None && p.ActivityTimes.HasFlag(t)).ToList(),
        p.AllowAssignments);

    private static Error Invalid(string field, string message) => new(
        ErrorCode.Validation,
        "Bitte prüfe deine Auswahl.",
        new Dictionary<string, string[]> { [field] = [message] });
}
