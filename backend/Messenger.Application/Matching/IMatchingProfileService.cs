using Messenger.Application.Common;
using Messenger.Application.Matching.Dtos;

namespace Messenger.Application.Matching;

/// <summary>Verwaltet die Matching-Angaben eines Nutzers: Interessen, Ziele, Präferenzen und den Onboarding-Status.</summary>
public interface IMatchingProfileService
{
    Task<MatchingProfileDto> GetAsync(Guid userId, CancellationToken ct);

    /// <summary>Ersetzt die Interessen vollständig. Nur freigegebene Katalog-Interessen sind erlaubt.</summary>
    Task<Result<MatchingProfileDto>> SetInterestsAsync(Guid userId, SetInterestsRequest request, CancellationToken ct);

    Task<Result<MatchingProfileDto>> SetGoalsAsync(Guid userId, SetGoalsRequest request, CancellationToken ct);

    Task<Result<MatchingProfileDto>> UpdatePreferencesAsync(Guid userId, UpdatePreferencesRequest request, CancellationToken ct);

    /// <summary>Beendet das Onboarding und nimmt den Nutzer in den Pool auf. Mehrfaches Aufrufen ändert nichts.</summary>
    Task<Result<MatchingProfileDto>> CompleteOnboardingAsync(Guid userId, CancellationToken ct);
}
