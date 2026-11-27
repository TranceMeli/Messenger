using Messenger.Domain.Groups;

namespace Messenger.Tests.Groups;

/// <summary>Die zentrale Rechtematrix, ohne Datenbank.</summary>
public class GroupPermissionsTests
{
    private static readonly GroupPermission[] All = Enum.GetValues<GroupPermission>();

    [Fact]
    public void Members_may_only_use_the_group_not_manage_it()
    {
        Assert.Equal(
            [GroupPermission.ViewGroup, GroupPermission.Leave, GroupPermission.Mute, GroupPermission.ReportMember],
            GroupPermissions.For(GroupRole.Member));
    }

    [Fact]
    public void Moderators_may_additionally_handle_reports_and_remove_members()
    {
        var rights = GroupPermissions.For(GroupRole.Moderator);

        Assert.Contains(GroupPermission.ViewReports, rights);
        Assert.Contains(GroupPermission.ResolveReports, rights);
        Assert.Contains(GroupPermission.RemoveMembers, rights);
        Assert.Contains(GroupPermission.DeleteMessages, rights);
        Assert.DoesNotContain(GroupPermission.EditGroupInfo, rights);
        Assert.DoesNotContain(GroupPermission.ManageRoles, rights);
    }

    [Fact]
    public void Admins_have_every_right()
    {
        // Schützt vor einem Fehler beim Erweitern: Ein neues Recht muss bewusst einer Rolle zugeordnet werden.
        Assert.Equal(All.Order(), GroupPermissions.For(GroupRole.Admin).Order());
    }

    [Fact]
    public void Every_role_includes_all_rights_of_the_lower_one()
    {
        Assert.Subset(GroupPermissions.For(GroupRole.Moderator).ToHashSet(), GroupPermissions.For(GroupRole.Member).ToHashSet());
        Assert.Subset(GroupPermissions.For(GroupRole.Admin).ToHashSet(), GroupPermissions.For(GroupRole.Moderator).ToHashSet());
    }

    [Fact]
    public void An_unknown_role_has_no_rights()
    {
        Assert.Empty(GroupPermissions.For((GroupRole)99));
        Assert.False(GroupPermissions.Has((GroupRole)99, GroupPermission.ViewGroup));
    }

    [Theory]
    [InlineData(GroupRole.Member, GroupPermission.ViewGroup, true)]
    [InlineData(GroupRole.Member, GroupPermission.ReportMember, true)]
    [InlineData(GroupRole.Member, GroupPermission.ViewReports, false)]
    [InlineData(GroupRole.Member, GroupPermission.RemoveMembers, false)]
    [InlineData(GroupRole.Member, GroupPermission.EditGroupInfo, false)]
    [InlineData(GroupRole.Moderator, GroupPermission.ViewReports, true)]
    [InlineData(GroupRole.Moderator, GroupPermission.RemoveMembers, true)]
    [InlineData(GroupRole.Member, GroupPermission.DeleteMessages, false)]
    [InlineData(GroupRole.Moderator, GroupPermission.DeleteMessages, true)]
    [InlineData(GroupRole.Admin, GroupPermission.DeleteMessages, true)]
    [InlineData(GroupRole.Moderator, GroupPermission.ManageRoles, false)]
    [InlineData(GroupRole.Admin, GroupPermission.ManageRoles, true)]
    [InlineData(GroupRole.Admin, GroupPermission.EditGroupInfo, true)]
    public void Has_answers_from_the_matrix(GroupRole role, GroupPermission permission, bool expected)
    {
        Assert.Equal(expected, GroupPermissions.Has(role, permission));
    }

    [Theory]
    [InlineData(GroupRole.Admin, GroupRole.Moderator, true)]
    [InlineData(GroupRole.Admin, GroupRole.Member, true)]
    [InlineData(GroupRole.Admin, GroupRole.Admin, false)]
    [InlineData(GroupRole.Moderator, GroupRole.Member, true)]
    [InlineData(GroupRole.Moderator, GroupRole.Moderator, false)]
    [InlineData(GroupRole.Moderator, GroupRole.Admin, false)]
    [InlineData(GroupRole.Member, GroupRole.Member, false)]
    [InlineData(GroupRole.Member, GroupRole.Moderator, false)]
    [InlineData(GroupRole.Member, GroupRole.Admin, false)]
    public void Measures_only_work_against_a_lower_role(GroupRole actor, GroupRole target, bool expected)
    {
        Assert.Equal(expected, GroupPermissions.CanActOn(actor, target));
    }

    [Theory]
    [InlineData(GroupRole.Admin, GroupRole.Member, GroupRole.Moderator, true)]
    [InlineData(GroupRole.Admin, GroupRole.Moderator, GroupRole.Member, true)]
    [InlineData(GroupRole.Admin, GroupRole.Member, GroupRole.Admin, false)]
    [InlineData(GroupRole.Admin, GroupRole.Moderator, GroupRole.Admin, false)]
    [InlineData(GroupRole.Admin, GroupRole.Admin, GroupRole.Member, false)]
    [InlineData(GroupRole.Admin, GroupRole.Member, GroupRole.Member, false)]
    [InlineData(GroupRole.Moderator, GroupRole.Member, GroupRole.Moderator, false)]
    [InlineData(GroupRole.Member, GroupRole.Member, GroupRole.Moderator, false)]
    public void Only_admins_assign_roles_and_never_create_a_second_admin(
        GroupRole actor, GroupRole current, GroupRole next, bool expected)
    {
        Assert.Equal(expected, GroupPermissions.CanChangeRole(actor, current, next));
    }
}
