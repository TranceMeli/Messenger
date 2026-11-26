using Messenger.Application.Catalog.Dtos;
using Messenger.Application.Common;

namespace Messenger.Application.Catalog;

/// <summary>Lesezugriff auf die Kataloge, aus denen Nutzer im Onboarding wählen.</summary>
public interface ICatalogService
{
    /// <summary>Freigegebene Interessen, nach Kategorien gruppiert und sortiert.</summary>
    Task<IReadOnlyList<InterestCategoryDto>> GetInterestsAsync(CancellationToken ct);

    Task<IReadOnlyList<GoalDto>> GetGoalsAsync(CancellationToken ct);

    /// <summary>
    /// Schlägt ein neues Interesse vor (ADR-006). Es bleibt ausstehend und nur für die Person sichtbar, bis genug
    /// verschiedene Personen dasselbe vorgeschlagen haben.
    /// </summary>
    Task<Result<SuggestInterestResultDto>> SuggestInterestAsync(Guid userId, SuggestInterestRequest request, CancellationToken ct);

    /// <summary>Die eigenen Vorschläge, die noch auf Freigabe warten.</summary>
    Task<IReadOnlyList<SuggestedInterestDto>> GetMySuggestionsAsync(Guid userId, CancellationToken ct);
}
