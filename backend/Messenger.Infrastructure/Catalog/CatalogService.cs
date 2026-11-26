using Messenger.Application.Catalog;
using Messenger.Application.Catalog.Dtos;
using Messenger.Application.Common;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Catalog;

public sealed class CatalogService(AppDbContext db, TimeProvider time) : ICatalogService
{
    public async Task<IReadOnlyList<InterestCategoryDto>> GetInterestsAsync(CancellationToken ct)
    {
        var categories = await db.InterestCategories
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .Select(c => new
            {
                c.Id,
                c.Key,
                c.Name,
                // Nur freigegebene Interessen. Ausstehende Vorschläge haben noch kein Matching-Gewicht (ADR-003).
                Interests = c.Interests
                    .Where(i => i.Status == InterestStatus.Approved)
                    .OrderBy(i => i.Name)
                    .Select(i => new InterestDto(i.Id, i.Key, i.Name))
                    .ToList(),
            })
            .ToListAsync(ct);

        return categories
            .Select(c => new InterestCategoryDto(c.Id, c.Key, c.Name, c.Interests))
            .ToList();
    }

    public async Task<IReadOnlyList<GoalDto>> GetGoalsAsync(CancellationToken ct) =>
        await db.ConversationGoals
            .AsNoTracking()
            .OrderBy(g => g.SortOrder)
            .Select(g => new GoalDto(g.Id, g.Key, g.Name, g.Description))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SuggestedInterestDto>> GetMySuggestionsAsync(Guid userId, CancellationToken ct) =>
        await db.InterestSuggestions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.Interest!.Status == InterestStatus.Pending)
            .OrderBy(s => s.CreatedAt)
            .Select(s => new SuggestedInterestDto(s.InterestId, s.Interest!.CategoryId, s.Interest.Name))
            .ToListAsync(ct);

    public async Task<Result<SuggestInterestResultDto>> SuggestInterestAsync(
        Guid userId, SuggestInterestRequest request, CancellationToken ct)
    {
        var name = InterestNaming.Normalize(request.Name);
        var key = InterestNaming.CreateKey(name);

        if (!await db.InterestCategories.AnyAsync(c => c.Id == request.CategoryId, ct))
            return Result.Failure<SuggestInterestResultDto>(new Error(ErrorCode.Validation, "Diese Kategorie gibt es nicht."));

        try
        {
            return await SuggestCoreAsync(userId, request.CategoryId, name, key, ct);
        }
        catch (DbUpdateException)
        {
            // Zwei Personen haben denselben neuen Namen gleichzeitig vorgeschlagen und die eindeutige Kennung hat
            // einen der beiden Versuche abgewiesen. Ein zweiter Versuch findet den inzwischen angelegten Eintrag.
            db.ChangeTracker.Clear();
            return await SuggestCoreAsync(userId, request.CategoryId, name, key, ct);
        }
    }

    private async Task<Result<SuggestInterestResultDto>> SuggestCoreAsync(
        Guid userId, int categoryId, string name, string key, CancellationToken ct)
    {
        var interest = await db.Interests.FirstOrDefaultAsync(i => i.Key == key, ct);

        if (interest is { Status: InterestStatus.Approved })
            return Outcome(SuggestionOutcome.AlreadyExists, interest);

        // Abgelehnte Namen bleiben gesperrt, sonst ließe sich eine Entscheidung durch erneutes Vorschlagen umgehen.
        if (interest is { Status: InterestStatus.Rejected })
            return Result.Failure<SuggestInterestResultDto>(
                new Error(ErrorCode.Conflict, "Dieses Interesse ist nicht verfügbar."));

        if (interest is not null
            && await db.InterestSuggestions.AnyAsync(s => s.InterestId == interest.Id && s.UserId == userId, ct))
            return Outcome(SuggestionOutcome.AlreadyPending, interest);

        var pending = await db.InterestSuggestions
            .CountAsync(s => s.UserId == userId && s.Interest!.Status == InterestStatus.Pending, ct);
        if (pending >= InterestNaming.MaxPendingPerUser)
            return Result.Failure<SuggestInterestResultDto>(new Error(
                ErrorCode.Conflict,
                $"Du hast schon {InterestNaming.MaxPendingPerUser} Vorschläge, die noch geprüft werden. Warte, bis einer freigegeben ist."));

        var now = time.GetUtcNow().UtcDateTime;
        var created = interest is null;
        if (created)
        {
            interest = new Interest
            {
                CategoryId = categoryId,
                Key = key,
                Name = name,
                Status = InterestStatus.Pending,
                SuggestedByUserId = userId,
                CreatedAt = now,
            };
            db.Interests.Add(interest);
        }

        db.InterestSuggestions.Add(new InterestSuggestion { Interest = interest, UserId = userId, CreatedAt = now });
        await db.SaveChangesAsync(ct);

        var supporters = await db.InterestSuggestions.CountAsync(s => s.InterestId == interest!.Id, ct);
        if (supporters >= InterestNaming.ApprovalThreshold)
        {
            interest!.Status = InterestStatus.Approved;
            await db.SaveChangesAsync(ct);
            return Outcome(SuggestionOutcome.Approved, interest);
        }

        return Outcome(created ? SuggestionOutcome.Created : SuggestionOutcome.Supported, interest!);
    }

    private static Result<SuggestInterestResultDto> Outcome(SuggestionOutcome outcome, Interest interest) =>
        Result.Success(new SuggestInterestResultDto(outcome, new InterestDto(interest.Id, interest.Key, interest.Name)));
}
