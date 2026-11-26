using Messenger.Application.Groups;
using Messenger.Application.Groups.Dtos;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Groups;

public sealed class GroupQueryService(AppDbContext db) : IGroupQueryService
{
    public async Task<IReadOnlyList<GroupSummaryDto>> GetMineAsync(Guid userId, CancellationToken ct)
    {
        var memberships = await db.GroupMembers.AsNoTracking()
            .Where(m => m.UserId == userId && m.Status == GroupMemberStatus.Active)
            .Select(m => new
            {
                m.GroupId,
                m.Role,
                m.IsMuted,
                m.JoinedAt,
                m.Group!.Name,
                m.Group.Topic,
                m.Group.Status,
                MemberCount = m.Group.Members.Count(x => x.Status == GroupMemberStatus.Active),
                InterestIds = m.Group.Interests.Select(i => i.InterestId).ToList(),
            })
            .ToListAsync(ct);
        if (memberships.Count == 0)
        {
            return [];
        }

        var groupIds = memberships.Select(m => m.GroupId).ToList();
        var interestNames = await db.Interests.AsNoTracking().ToDictionaryAsync(i => i.Id, i => i.Name, ct);

        // Pro Gruppe zählt das jüngste Ergebnis. Es erklärt, warum der Nutzer dort gelandet ist.
        var results = await db.MatchingResults.AsNoTracking()
            .Where(r => r.UserId == userId && groupIds.Contains(r.GroupId))
            .ToListAsync(ct);
        var latestByGroup = results
            .GroupBy(r => r.GroupId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).First());

        return memberships
            .OrderByDescending(m => m.JoinedAt)
            .Select(m => new GroupSummaryDto(
                m.GroupId,
                m.Name,
                m.Topic.ToString(),
                m.Status.ToString(),
                m.MemberCount,
                m.Role.ToString(),
                m.IsMuted,
                m.JoinedAt,
                m.InterestIds.Select(id => interestNames.GetValueOrDefault(id, string.Empty)).Where(n => n.Length > 0).ToList(),
                latestByGroup.TryGetValue(m.GroupId, out var result)
                    ? result.Reasons.Select(r => new MatchReasonDto(r.Code, r.Items)).ToList()
                    : []))
            .ToList();
    }
}
