using Messenger.Application.Matching;
using Messenger.Application.Matching.Dtos;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Matching;

public sealed class MatchingStatusService(AppDbContext db, IMatchingRunState runState) : IMatchingStatusService
{
    public async Task<MatchingStatusDto> GetAsync(Guid userId, CancellationToken ct)
    {
        var completedAt = await db.MatchingPreferences.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.OnboardingCompletedAt)
            .FirstOrDefaultAsync(ct);
        var groupCount = await db.GroupMembers.CountAsync(
            m => m.UserId == userId && m.Status == GroupMemberStatus.Active, ct);

        if (completedAt is null)
        {
            return new MatchingStatusDto(MatchingState.NeedsOnboarding, null, runState.LastRunAt, groupCount);
        }

        return groupCount > 0
            ? new MatchingStatusDto(MatchingState.InGroup, null, runState.LastRunAt, groupCount)
            : new MatchingStatusDto(MatchingState.Waiting, completedAt, runState.LastRunAt, 0);
    }
}
