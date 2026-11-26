using Messenger.Application.Groups.Dtos;

namespace Messenger.Application.Groups;

public interface IGroupQueryService
{
    /// <summary>Die aktiven Gruppen des Nutzers, die zuletzt beigetretene zuerst.</summary>
    Task<IReadOnlyList<GroupSummaryDto>> GetMineAsync(Guid userId, CancellationToken ct);
}
