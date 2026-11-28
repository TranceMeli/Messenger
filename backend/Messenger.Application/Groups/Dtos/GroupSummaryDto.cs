namespace Messenger.Application.Groups.Dtos;

/// <param name="Topic">Themenfarbe laut Design System, z. B. „Creativity“.</param>
/// <param name="Role">Rolle des Nutzers in dieser Gruppe.</param>
/// <param name="Interests">Namen der Interessen, die die Gruppe prägen.</param>
/// <param name="SeeksMembers">Die Gruppe ist klein geworden (z. B. nach Austritten) und wird beim Matching zuerst aufgefüllt.</param>
/// <param name="Reasons">Warum der Nutzer dieser Gruppe zugeordnet wurde, als Codes mit Details (siehe <c>MatchReason</c>).</param>
public sealed record GroupSummaryDto(
    Guid Id,
    string Name,
    string Topic,
    string Status,
    int MemberCount,
    string Role,
    bool IsMuted,
    DateTime JoinedAt,
    IReadOnlyList<string> Interests,
    IReadOnlyList<MatchReasonDto> Reasons,
    bool SeeksMembers);
