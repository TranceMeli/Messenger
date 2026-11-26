using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Groups;

public sealed class GroupAuthorizer(AppDbContext db) : IGroupAuthorizer
{
    // Bewusst eine einzige Meldung für „gibt es nicht“ und „darfst du nicht sehen“.
    private static readonly Error NotFound = new(ErrorCode.NotFound, "Gruppe nicht gefunden.");

    public async Task<GroupAccess?> GetAccessAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var role = await ActiveRoleAsync(userId, groupId, ct);
        return role is { } r ? new GroupAccess(groupId, r, GroupPermissions.For(r)) : null;
    }

    public async Task<Result<GroupAccess>> RequireAsync(
        Guid userId, Guid groupId, GroupPermission permission, CancellationToken ct)
    {
        var access = await GetAccessAsync(userId, groupId, ct);
        if (access is null)
        {
            return NotFound;
        }

        return access.Can(permission)
            ? access
            : new Error(ErrorCode.Forbidden, "Dafür fehlt dir die Berechtigung in dieser Gruppe.");
    }

    public async Task<Result<GroupAccess>> RequireOnMemberAsync(
        Guid userId, Guid groupId, Guid targetUserId, GroupPermission permission, CancellationToken ct)
    {
        var required = await RequireAsync(userId, groupId, permission, ct);
        if (!required.IsSuccess)
        {
            return required;
        }

        var targetRole = await ActiveRoleAsync(targetUserId, groupId, ct);
        if (targetRole is null)
        {
            return new Error(ErrorCode.NotFound, "Mitglied nicht gefunden.");
        }

        if (targetUserId == userId || !GroupPermissions.CanActOn(required.Value.Role, targetRole.Value))
        {
            return new Error(ErrorCode.Forbidden, "Gegen dieses Mitglied darfst du das nicht tun.");
        }

        return required;
    }

    private async Task<GroupRole?> ActiveRoleAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var role = await db.GroupMembers.AsNoTracking()
            .Where(m => m.UserId == userId && m.GroupId == groupId && m.Status == GroupMemberStatus.Active)
            .Select(m => (GroupRole?)m.Role)
            .FirstOrDefaultAsync(ct);
        return role;
    }
}
