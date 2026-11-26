using Messenger.Application.Matching.Dtos;

namespace Messenger.Application.Matching;

public interface IMatchingStatusService
{
    Task<MatchingStatusDto> GetAsync(Guid userId, CancellationToken ct);
}
