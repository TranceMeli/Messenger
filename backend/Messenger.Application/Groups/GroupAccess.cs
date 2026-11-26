using Messenger.Domain.Groups;

namespace Messenger.Application.Groups;

/// <summary>Die Rolle des Nutzers in einer Gruppe und seine Rechte dort.</summary>
public sealed record GroupAccess(Guid GroupId, GroupRole Role, IReadOnlyList<GroupPermission> Permissions)
{
    public bool Can(GroupPermission permission) => Permissions.Contains(permission);
}
