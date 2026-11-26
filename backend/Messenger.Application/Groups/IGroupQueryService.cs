using Messenger.Application.Common;
using Messenger.Application.Groups.Dtos;

namespace Messenger.Application.Groups;

public interface IGroupQueryService
{
    /// <summary>Die aktiven Gruppen des Nutzers, die zuletzt beigetretene zuerst.</summary>
    Task<IReadOnlyList<GroupSummaryDto>> GetMineAsync(Guid userId, CancellationToken ct);

    /// <summary>Die Gruppe mit ihren Mitgliedern. Für Nicht-Mitglieder <c>NotFound</c>, damit keine Existenz verraten wird.</summary>
    Task<Result<GroupDetailDto>> GetDetailAsync(Guid userId, Guid groupId, CancellationToken ct);
}
