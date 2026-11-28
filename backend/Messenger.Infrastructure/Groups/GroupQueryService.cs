using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Groups.Dtos;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching.Engine;
using Microsoft.Extensions.Options;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Groups;

public sealed class GroupQueryService(
    AppDbContext db,
    IOptions<MatchingOptions> matching,
    IGroupAuthorizer authorizer) : IGroupQueryService
{
    public async Task<Result<GroupDetailDto>> GetDetailAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.ViewGroup, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var access = allowed.Value;
        var group = await db.Groups.AsNoTracking()
            .Where(g => g.Id == groupId)
            .Select(g => new { g.Id, g.Name, g.Description, g.Topic, g.CreatedAt, InterestIds = g.Interests.Select(i => i.InterestId).ToList() })
            .SingleAsync(ct);
        var interestNames = await db.Interests.AsNoTracking().ToDictionaryAsync(i => i.Id, i => i.Name, ct);

        var rows = await (
                from m in db.GroupMembers.AsNoTracking()
                where m.GroupId == groupId && m.Status == GroupMemberStatus.Active
                join p in db.UserProfiles.AsNoTracking() on m.UserId equals p.UserId into profiles
                from p in profiles.DefaultIfEmpty()
                select new { m.UserId, m.Role, m.JoinedAt, Profile = p })
            .ToListAsync(ct);

        // „Zuletzt online“ nur für Mitglieder, die es freigegeben haben, und nur auf den Tag genau: Wer nachsieht, soll nicht
        // sekundengenau erfahren, wann jemand zuletzt da war. Als Lebenszeichen dient das letzte Gerät (Anmeldung oder
        // Erneuerung der Sitzung, solange die App offen ist).
        var visibleIds = rows.Where(r => r.Profile is { ShowLastSeen: true } && r.UserId != userId).Select(r => r.UserId).ToList();
        var lastSeen = visibleIds.Count == 0
            ? new Dictionary<Guid, DateTime>()
            : (await db.Devices.AsNoTracking()
                .Where(d => visibleIds.Contains(d.UserId))
                .GroupBy(d => d.UserId)
                .Select(g => new { UserId = g.Key, At = g.Max(d => d.LastSeenAt) })
                .ToListAsync(ct)).ToDictionary(x => x.UserId, x => x.At.Date);

        // Andere sehen nur, was das Mitglied freigegeben hat. Die eigenen Angaben kennt man ohnehin.
        var members = rows
            .OrderByDescending(r => r.Role)
            .ThenBy(r => r.JoinedAt)
            .ThenBy(r => r.UserId)
            .Select(r => new GroupMemberDto(
                r.UserId,
                r.Profile?.DisplayName ?? "Mitglied",
                r.Role.ToString(),
                r.JoinedAt,
                r.UserId == userId,
                r.Profile is { ShowBio: true } && !string.IsNullOrWhiteSpace(r.Profile.Bio) ? r.Profile.Bio : null,
                r.Profile is { ShowLanguageAndTimeZone: true } ? r.Profile.Language : null,
                r.Profile is { ShowLanguageAndTimeZone: true } ? r.Profile.TimeZone : null,
                lastSeen.TryGetValue(r.UserId, out var day) ? DateTime.SpecifyKind(day, DateTimeKind.Utc) : null))
            .ToList();

        return new GroupDetailDto(
            group.Id,
            group.Name,
            group.Description,
            group.Topic.ToString(),
            members.Count,
            members.Count < matching.Value.MinActiveMembers,
            group.CreatedAt,
            group.InterestIds.Select(id => interestNames.GetValueOrDefault(id, string.Empty)).Where(n => n.Length > 0).ToList(),
            access.Role.ToString(),
            access.Permissions.Select(p => p.ToString()).ToList(),
            members);
    }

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
                    : [],
                m.MemberCount < matching.Value.MinActiveMembers))
            .ToList();
    }
}
