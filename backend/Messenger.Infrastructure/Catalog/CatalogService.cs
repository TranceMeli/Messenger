using Messenger.Application.Catalog;
using Messenger.Application.Catalog.Dtos;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Catalog;

public sealed class CatalogService(AppDbContext db) : ICatalogService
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
}
