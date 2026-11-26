namespace Messenger.Application.Matching.Dtos;

/// <param name="State">Wo der Nutzer im Matching steht.</param>
/// <param name="WaitingSince">Seit wann er im Pool wartet. Nur im Zustand „Waiting“ gesetzt.</param>
/// <param name="LastCheckedAt">Wann der Matching-Job zuletzt gelaufen ist. <c>null</c>, wenn seit dem Serverstart noch kein Lauf stattfand.</param>
/// <param name="GroupCount">Anzahl aktiver Gruppenmitgliedschaften.</param>
public sealed record MatchingStatusDto(
    MatchingState State,
    DateTime? WaitingSince,
    DateTime? LastCheckedAt,
    int GroupCount);
