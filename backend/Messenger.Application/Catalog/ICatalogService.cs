using Messenger.Application.Catalog.Dtos;

namespace Messenger.Application.Catalog;

/// <summary>Lesezugriff auf die Kataloge, aus denen Nutzer im Onboarding wählen.</summary>
public interface ICatalogService
{
    /// <summary>Freigegebene Interessen, nach Kategorien gruppiert und sortiert.</summary>
    Task<IReadOnlyList<InterestCategoryDto>> GetInterestsAsync(CancellationToken ct);

    Task<IReadOnlyList<GoalDto>> GetGoalsAsync(CancellationToken ct);
}
