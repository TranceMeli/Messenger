using System.Net;
using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Groups.Dtos;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Groups;

/// <summary>Der zentrale Rechteprüfer gegen die echte Datenbank und über die HTTP-API. Jeder Test hat eine frische Datenbank.</summary>
public sealed class GroupAuthorizerTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private int _counter;

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private async Task<Guid> AddUserAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var number = ++_counter;
        var user = new ApplicationUser { UserName = $"u{number}", Email = $"u{number}@example.test" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Guid> AddGroupAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var group = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = DateTime.UtcNow, LastActivityAt = DateTime.UtcNow };
        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return group.Id;
    }

    private async Task AddMemberAsync(Guid groupId, Guid userId, GroupRole role, GroupMemberStatus status = GroupMemberStatus.Active)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.GroupMembers.Add(new GroupMember
        {
            GroupId = groupId,
            UserId = userId,
            Role = role,
            Status = status,
            JoinedAt = DateTime.UtcNow,
            LeftAt = status == GroupMemberStatus.Active ? null : DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    private async Task<T> WithAuthorizerAsync<T>(Func<IGroupAuthorizer, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IGroupAuthorizer>());
    }

    private Task<Result<GroupAccess>> Require(Guid user, Guid group, GroupPermission permission) =>
        WithAuthorizerAsync(a => a.RequireAsync(user, group, permission, CancellationToken.None));

    private Task<Result<GroupAccess>> RequireOn(Guid actor, Guid group, Guid target, GroupPermission permission) =>
        WithAuthorizerAsync(a => a.RequireOnMemberAsync(actor, group, target, permission, CancellationToken.None));

    private static void AssertError(Result result, ErrorCode expected)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expected, result.Error!.Code);
    }

    // --- Zugriff -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Active_members_get_their_role_and_its_rights()
    {
        var group = await AddGroupAsync();
        var user = await AddUserAsync();
        await AddMemberAsync(group, user, GroupRole.Moderator);

        var access = await WithAuthorizerAsync(a => a.GetAccessAsync(user, group, CancellationToken.None));

        Assert.NotNull(access);
        Assert.Equal(GroupRole.Moderator, access!.Role);
        Assert.Equal(GroupPermissions.For(GroupRole.Moderator), access.Permissions);
    }

    [Fact]
    public async Task Strangers_have_no_access()
    {
        var group = await AddGroupAsync();
        var stranger = await AddUserAsync();

        Assert.Null(await WithAuthorizerAsync(a => a.GetAccessAsync(stranger, group, CancellationToken.None)));
        AssertError(await Require(stranger, group, GroupPermission.ViewGroup), ErrorCode.NotFound);
    }

    [Theory]
    [InlineData(GroupMemberStatus.Left)]
    [InlineData(GroupMemberStatus.Removed)]
    public async Task Former_members_lose_access_completely(GroupMemberStatus status)
    {
        var group = await AddGroupAsync();
        var user = await AddUserAsync();
        await AddMemberAsync(group, user, GroupRole.Admin, status);

        AssertError(await Require(user, group, GroupPermission.ViewGroup), ErrorCode.NotFound);
    }

    [Fact]
    public async Task A_membership_in_one_group_gives_no_rights_in_another()
    {
        var groupA = await AddGroupAsync();
        var groupB = await AddGroupAsync();
        var user = await AddUserAsync();
        await AddMemberAsync(groupA, user, GroupRole.Admin);

        AssertError(await Require(user, groupB, GroupPermission.EditGroupInfo), ErrorCode.NotFound);
    }

    [Fact]
    public async Task An_unknown_group_looks_exactly_like_a_group_the_user_may_not_see()
    {
        var group = await AddGroupAsync();
        var stranger = await AddUserAsync();

        var existing = await Require(stranger, group, GroupPermission.ViewGroup);
        var missing = await Require(stranger, Guid.NewGuid(), GroupPermission.ViewGroup);

        Assert.Equal(existing.Error!.Code, missing.Error!.Code);
        Assert.Equal(existing.Error.Message, missing.Error.Message);
    }

    // --- Rechte je Rolle ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(GroupRole.Member, GroupPermission.ViewGroup, true)]
    [InlineData(GroupRole.Member, GroupPermission.Leave, true)]
    [InlineData(GroupRole.Member, GroupPermission.ViewReports, false)]
    [InlineData(GroupRole.Member, GroupPermission.EditGroupInfo, false)]
    [InlineData(GroupRole.Moderator, GroupPermission.ResolveReports, true)]
    [InlineData(GroupRole.Moderator, GroupPermission.ManageRoles, false)]
    [InlineData(GroupRole.Admin, GroupPermission.ManageRoles, true)]
    public async Task Rights_follow_the_matrix(GroupRole role, GroupPermission permission, bool allowed)
    {
        var group = await AddGroupAsync();
        var user = await AddUserAsync();
        await AddMemberAsync(group, user, role);

        var result = await Require(user, group, permission);

        if (allowed)
        {
            Assert.True(result.IsSuccess);
        }
        else
        {
            AssertError(result, ErrorCode.Forbidden);
        }
    }

    // --- Maßnahmen gegen andere Mitglieder ---------------------------------------------------------------------

    [Theory]
    [InlineData(GroupRole.Moderator, GroupRole.Member, true)]
    [InlineData(GroupRole.Admin, GroupRole.Moderator, true)]
    [InlineData(GroupRole.Admin, GroupRole.Member, true)]
    [InlineData(GroupRole.Moderator, GroupRole.Moderator, false)]
    [InlineData(GroupRole.Moderator, GroupRole.Admin, false)]
    [InlineData(GroupRole.Admin, GroupRole.Admin, false)]
    public async Task Removing_members_only_works_against_a_lower_role(GroupRole actorRole, GroupRole targetRole, bool allowed)
    {
        var group = await AddGroupAsync();
        var actor = await AddUserAsync();
        var target = await AddUserAsync();
        await AddMemberAsync(group, actor, actorRole);
        await AddMemberAsync(group, target, targetRole);

        var result = await RequireOn(actor, group, target, GroupPermission.RemoveMembers);

        if (allowed)
        {
            Assert.True(result.IsSuccess);
        }
        else
        {
            AssertError(result, ErrorCode.Forbidden);
        }
    }

    [Fact]
    public async Task Members_cannot_take_measures_even_against_other_members()
    {
        var group = await AddGroupAsync();
        var actor = await AddUserAsync();
        var target = await AddUserAsync();
        await AddMemberAsync(group, actor, GroupRole.Member);
        await AddMemberAsync(group, target, GroupRole.Member);

        AssertError(await RequireOn(actor, group, target, GroupPermission.RemoveMembers), ErrorCode.Forbidden);
    }

    [Fact]
    public async Task Nobody_can_take_a_measure_against_themselves()
    {
        var group = await AddGroupAsync();
        var admin = await AddUserAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin);

        AssertError(await RequireOn(admin, group, admin, GroupPermission.RemoveMembers), ErrorCode.Forbidden);
    }

    [Fact]
    public async Task A_target_who_is_not_in_the_group_anymore_cannot_be_acted_on()
    {
        var group = await AddGroupAsync();
        var admin = await AddUserAsync();
        var gone = await AddUserAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin);
        await AddMemberAsync(group, gone, GroupRole.Member, GroupMemberStatus.Left);

        AssertError(await RequireOn(admin, group, gone, GroupPermission.RemoveMembers), ErrorCode.NotFound);
        AssertError(await RequireOn(admin, group, Guid.NewGuid(), GroupPermission.RemoveMembers), ErrorCode.NotFound);
    }

    [Fact]
    public async Task Outsiders_cannot_take_measures_and_learn_nothing_about_the_group()
    {
        var group = await AddGroupAsync();
        var member = await AddUserAsync();
        var outsider = await AddUserAsync();
        await AddMemberAsync(group, member, GroupRole.Member);

        AssertError(await RequireOn(outsider, group, member, GroupPermission.RemoveMembers), ErrorCode.NotFound);
    }

    // --- HTTP --------------------------------------------------------------------------------------------------

    private async Task<(HttpClient Client, Guid UserId)> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return (client, auth.User.Id);
    }

    [Fact]
    public async Task The_permissions_endpoint_requires_authentication()
    {
        var group = await AddGroupAsync();

        var response = await _factory.CreateClient().GetAsync($"/api/groups/{group}/permissions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(GroupRole.Member)]
    [InlineData(GroupRole.Moderator)]
    [InlineData(GroupRole.Admin)]
    public async Task The_permissions_endpoint_returns_role_and_rights_from_the_matrix(GroupRole role)
    {
        var group = await AddGroupAsync();
        var (client, userId) = await SignedInAsync();
        await AddMemberAsync(group, userId, role);

        var response = await client.GetAsync($"/api/groups/{group}/permissions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.ReadAsync<GroupPermissionsDto>();
        Assert.Equal(group, dto.GroupId);
        Assert.Equal(role.ToString(), dto.Role);
        Assert.Equal(GroupPermissions.For(role).Select(p => p.ToString()), dto.Permissions);
    }

    [Fact]
    public async Task Strangers_and_unknown_groups_get_the_same_404()
    {
        var group = await AddGroupAsync();
        var (client, _) = await SignedInAsync();

        var existing = await client.GetAsync($"/api/groups/{group}/permissions");
        var unknown = await client.GetAsync($"/api/groups/{Guid.NewGuid()}/permissions");

        Assert.Equal(HttpStatusCode.NotFound, existing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        // Die Anfrage-ID ist je Aufruf verschieden. Alles andere muss gleich sein, sonst verriete der Unterschied die Gruppe.
        static string WithoutTraceId(string body) =>
            System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "\"traceId\":\"-\"");
        Assert.Equal(
            WithoutTraceId(await existing.Content.ReadAsStringAsync()),
            WithoutTraceId(await unknown.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task A_member_who_left_gets_a_404_from_the_endpoint()
    {
        var group = await AddGroupAsync();
        var (client, userId) = await SignedInAsync();
        await AddMemberAsync(group, userId, GroupRole.Member, GroupMemberStatus.Left);

        var response = await client.GetAsync($"/api/groups/{group}/permissions");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Users_only_see_their_own_role()
    {
        var group = await AddGroupAsync();
        var (adminClient, adminId) = await SignedInAsync();
        var (memberClient, memberId) = await SignedInAsync();
        await AddMemberAsync(group, adminId, GroupRole.Admin);
        await AddMemberAsync(group, memberId, GroupRole.Member);

        var admin = await (await adminClient.GetAsync($"/api/groups/{group}/permissions")).ReadAsync<GroupPermissionsDto>();
        var member = await (await memberClient.GetAsync($"/api/groups/{group}/permissions")).ReadAsync<GroupPermissionsDto>();

        Assert.Equal("Admin", admin.Role);
        Assert.Equal("Member", member.Role);
        Assert.DoesNotContain("ManageRoles", member.Permissions);
    }

    [Fact]
    public async Task The_permissions_endpoint_does_not_change_anything()
    {
        var group = await AddGroupAsync();
        var (client, userId) = await SignedInAsync();
        await AddMemberAsync(group, userId, GroupRole.Admin);

        await client.GetAsync($"/api/groups/{group}/permissions");

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.GroupMembers.CountAsync(m => m.GroupId == group));
    }
}
