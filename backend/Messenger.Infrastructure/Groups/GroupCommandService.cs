using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Matching;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Groups;

public sealed class GroupCommandService(
    AppDbContext db, IGroupAuthorizer authorizer, IChatEvents events, TimeProvider time) : IGroupCommandService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result> LeaveAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        // Gleiche Sperre wie der Matching-Lauf: Ein Austritt passiert nie mittendrin.
        await MatchingGate.Semaphore.WaitAsync(ct);
        try
        {
            var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.Leave, ct);
            if (!allowed.IsSuccess)
            {
                return Result.Failure(allowed.Error!);
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LeaveCoreAsync(userId, groupId, ct);
            await transaction.CommitAsync(ct);
            // Der Chat entzieht dem Ausgetretenen sofort den Zugriff (er ergibt sich aus der Mitgliedschaft). Das Ereignis informiert die Clients.
            await events.GroupMemberLeftAsync(groupId, userId, ct);
            return Result.Success();
        }
        finally
        {
            MatchingGate.Semaphore.Release();
        }
    }

    private async Task LeaveCoreAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var now = Now;
        var members = await db.GroupMembers
            .Where(m => m.GroupId == groupId && m.Status == GroupMemberStatus.Active)
            .ToListAsync(ct);
        var leaving = members.Single(m => m.UserId == userId);

        leaving.Status = GroupMemberStatus.Left;
        leaving.LeftAt = now;
        db.GroupJoinHistory.Add(new GroupJoinHistory
        {
            UserId = userId,
            GroupId = groupId,
            Event = GroupJoinEvent.Left,
            OccurredAt = now,
        });

        var group = await db.Groups.SingleAsync(g => g.Id == groupId, ct);
        group.LastActivityAt = now;

        var remaining = members.Where(m => m.Id != leaving.Id).ToList();
        if (remaining.Count == 0)
        {
            // Die Gruppe bleibt mit allen Daten erhalten, nimmt aber niemanden mehr auf (Prompt 2.4).
            group.Status = GroupStatus.Archived;
        }
        else if (leaving.Role == GroupRole.Admin)
        {
            NextAdmin(remaining).Role = GroupRole.Admin;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Nachfolge (ADR-004): Ein Moderator rückt auf, sonst das dienstälteste Mitglied. Bei gleichem Beitrittsdatum
    /// entscheidet die Mitglieds-ID, damit das Ergebnis immer dasselbe ist.
    /// </summary>
    private static GroupMember NextAdmin(IReadOnlyList<GroupMember> remaining) =>
        remaining
            .OrderByDescending(m => m.Role == GroupRole.Moderator)
            .ThenBy(m => m.JoinedAt)
            .ThenBy(m => m.Id)
            .First();

    public async Task<Result> UpdateInfoAsync(Guid userId, Guid groupId, string name, string? description, CancellationToken ct)
    {
        var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.EditGroupInfo, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        var group = await db.Groups.SingleAsync(g => g.Id == groupId, ct);
        group.Name = name.Trim();
        group.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        group.LastActivityAt = Now;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> SetMemberRoleAsync(
        Guid userId, Guid groupId, Guid targetUserId, GroupRole newRole, CancellationToken ct)
    {
        // Die Rolle wird gelesen und geschrieben. Dieselbe Sperre wie beim Austritt verhindert, dass ein
        // gleichzeitiger Austritt des Admins die Nachfolge und diese Änderung durcheinanderbringt.
        await MatchingGate.Semaphore.WaitAsync(ct);
        try
        {
            var allowed = await authorizer.RequireOnMemberAsync(userId, groupId, targetUserId, GroupPermission.ManageRoles, ct);
            if (!allowed.IsSuccess)
            {
                return Result.Failure(allowed.Error!);
            }

            var target = await db.GroupMembers.SingleAsync(
                m => m.GroupId == groupId && m.UserId == targetUserId && m.Status == GroupMemberStatus.Active, ct);
            if (target.Role == newRole)
            {
                return Result.Success();
            }

            if (!GroupPermissions.CanChangeRole(allowed.Value.Role, target.Role, newRole))
            {
                return Result.Failure(new Error(ErrorCode.Forbidden, "Diese Rolle kann nicht vergeben werden."));
            }

            target.Role = newRole;
            await db.SaveChangesAsync(ct);
            return Result.Success();
        }
        finally
        {
            MatchingGate.Semaphore.Release();
        }
    }

    public async Task<Result> SetMutedAsync(Guid userId, Guid groupId, bool muted, CancellationToken ct)
    {
        var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.Mute, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        var member = await db.GroupMembers.SingleAsync(
            m => m.GroupId == groupId && m.UserId == userId && m.Status == GroupMemberStatus.Active, ct);
        if (member.IsMuted != muted)
        {
            member.IsMuted = muted;
            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }
}
