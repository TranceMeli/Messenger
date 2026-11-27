namespace Messenger.Domain.Groups;

/// <summary>
/// Die zentrale Rechtematrix für Gruppen. Reine Logik ohne Datenbank, damit sie vollständig getestet werden kann.
/// Der serverseitige Prüfer (<c>IGroupAuthorizer</c>) stützt sich ausschließlich darauf.
/// </summary>
public static class GroupPermissions
{
    private static readonly GroupPermission[] MemberRights =
    [
        GroupPermission.ViewGroup,
        GroupPermission.Leave,
        GroupPermission.Mute,
        GroupPermission.ReportMember,
    ];

    private static readonly GroupPermission[] ModeratorRights =
    [
        .. MemberRights,
        GroupPermission.ViewReports,
        GroupPermission.ResolveReports,
        GroupPermission.RemoveMembers,
        GroupPermission.DeleteMessages,
    ];

    private static readonly GroupPermission[] AdminRights =
    [
        .. ModeratorRights,
        GroupPermission.EditGroupInfo,
        GroupPermission.ManageRoles,
    ];

    /// <summary>Alle Rechte einer Rolle, in fester Reihenfolge.</summary>
    public static IReadOnlyList<GroupPermission> For(GroupRole role) => role switch
    {
        GroupRole.Admin => AdminRights,
        GroupRole.Moderator => ModeratorRights,
        GroupRole.Member => MemberRights,
        _ => [],
    };

    public static bool Has(GroupRole role, GroupPermission permission) => For(role).Contains(permission);

    /// <summary>
    /// Ob ein Mitglied mit der Rolle <paramref name="actor"/> gegen ein Mitglied mit der Rolle <paramref name="target"/>
    /// vorgehen darf (verwarnen, entfernen). Es geht nur gegen eine niedrigere Rolle: Moderatoren treffen Mitglieder,
    /// Admins treffen Moderatoren und Mitglieder. Admins untereinander und Selbstmaßnahmen sind ausgeschlossen.
    /// </summary>
    public static bool CanActOn(GroupRole actor, GroupRole target) => actor > target;

    /// <summary>
    /// Ob <paramref name="actor"/> die Rolle eines anderen Mitglieds auf <paramref name="newRole"/> setzen darf.
    /// Nur Admins vergeben Rollen, nur zwischen Mitglied und Moderator. Ein zweiter Admin entsteht dadurch nie.
    /// Admins wechseln nur durch die Nachfolgeregel beim Austritt.
    /// </summary>
    public static bool CanChangeRole(GroupRole actor, GroupRole targetCurrent, GroupRole newRole) =>
        Has(actor, GroupPermission.ManageRoles)
        && targetCurrent != GroupRole.Admin
        && newRole is GroupRole.Member or GroupRole.Moderator
        && newRole != targetCurrent;
}
