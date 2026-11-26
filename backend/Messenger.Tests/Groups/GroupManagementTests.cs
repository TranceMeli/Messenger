using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
using Messenger.Application.Profiles.Dtos;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Groups;

/// <summary>Gruppendetail, Gruppeninfo und Rollenvergabe über die HTTP-API.</summary>
public sealed class GroupManagementTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Guid> AddGroupAsync()
    {
        var group = new Group { Name = "Testgruppe", Description = "Alt", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
        await WithDbAsync(async db =>
        {
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return 0;
        });
        return group.Id;
    }

    private Task AddMemberAsync(Guid groupId, Guid userId, GroupRole role, int joinedMinutes = 0) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = groupId, UserId = userId, Role = role, Status = GroupMemberStatus.Active, JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    private async Task<(HttpClient Client, Guid UserId)> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return (client, auth.User.Id);
    }

    /// <summary>Gruppe mit Admin, Moderator und Mitglied, jeweils mit eigenem Client.</summary>
    private async Task<Team> TeamAsync()
    {
        var group = await AddGroupAsync();
        var admin = await SignedInAsync();
        var moderator = await SignedInAsync();
        var member = await SignedInAsync();
        await AddMemberAsync(group, admin.UserId, GroupRole.Admin, 0);
        await AddMemberAsync(group, moderator.UserId, GroupRole.Moderator, 1);
        await AddMemberAsync(group, member.UserId, GroupRole.Member, 2);
        return new Team(group, admin, moderator, member);
    }

    private sealed record Team(
        Guid Group,
        (HttpClient Client, Guid UserId) Admin,
        (HttpClient Client, Guid UserId) Moderator,
        (HttpClient Client, Guid UserId) Member);

    private static Task<HttpResponseMessage> SetRole(HttpClient client, Guid group, Guid target, string role) =>
        client.PutAsJsonAsync($"/api/groups/{group}/members/{target}/role", new SetMemberRoleRequest(role));

    private static Task<HttpResponseMessage> Edit(HttpClient client, Guid group, string name, string? description = null) =>
        client.PutAsJsonAsync($"/api/groups/{group}", new UpdateGroupInfoRequest(name, description));

    private Task<GroupRole> RoleOfAsync(Guid group, Guid user) =>
        WithDbAsync(async db => (await db.GroupMembers.SingleAsync(m => m.GroupId == group && m.UserId == user)).Role);

    // --- Detail ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Members_see_the_group_with_members_sorted_by_role_then_seniority()
    {
        var team = await TeamAsync();

        var detail = await team.Member.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{team.Group}");

        Assert.Equal("Testgruppe", detail!.Name);
        Assert.Equal(3, detail.MemberCount);
        Assert.Equal(["Admin", "Moderator", "Member"], detail.Members.Select(m => m.Role));
        Assert.Equal("Member", detail.MyRole);
        Assert.Equal(team.Member.UserId, detail.Members.Single(m => m.IsMe).UserId);
        Assert.False(detail.SeeksMembers);
    }

    [Fact]
    public async Task The_detail_lists_my_rights_so_the_ui_can_offer_the_right_buttons()
    {
        var team = await TeamAsync();

        var admin = await team.Admin.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{team.Group}");
        var member = await team.Member.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{team.Group}");

        Assert.Contains("ManageRoles", admin!.Permissions);
        Assert.DoesNotContain("ManageRoles", member!.Permissions);
    }

    [Fact]
    public async Task Strangers_and_unknown_groups_get_the_same_404_for_the_detail()
    {
        var team = await TeamAsync();
        var (stranger, _) = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/groups/{team.Group}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/groups/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task The_detail_requires_authentication()
    {
        var team = await TeamAsync();

        var response = await _factory.CreateClient().GetAsync($"/api/groups/{team.Group}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Only_released_profile_details_are_visible_to_other_members()
    {
        var team = await TeamAsync();
        await team.Moderator.Client.PutAsJsonAsync("/api/profile/me", new UpdateProfileRequest(
            "Mo", "Ich male gern.", "en-GB", "Europe/London", ShowBio: true, ShowLanguageAndTimeZone: false, ShowLastSeen: false));
        await team.Admin.Client.PutAsJsonAsync("/api/profile/me", new UpdateProfileRequest(
            "Ad", "Geheim", "de", "Europe/Berlin", ShowBio: false, ShowLanguageAndTimeZone: true, ShowLastSeen: false));

        var detail = await team.Member.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{team.Group}");

        var moderator = detail!.Members.Single(m => m.UserId == team.Moderator.UserId);
        Assert.Equal("Mo", moderator.DisplayName);
        Assert.Equal("Ich male gern.", moderator.Bio);
        Assert.Null(moderator.Language);
        Assert.Null(moderator.TimeZone);
        var admin = detail.Members.Single(m => m.UserId == team.Admin.UserId);
        Assert.Null(admin.Bio);
        Assert.Equal("de", admin.Language);
        Assert.Equal("Europe/Berlin", admin.TimeZone);
    }

    [Fact]
    public async Task The_detail_never_contains_email_addresses()
    {
        var team = await TeamAsync();

        var json = await (await team.Member.Client.GetAsync($"/api/groups/{team.Group}")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("@example.test", json);
        Assert.DoesNotContain("email", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Former_members_no_longer_see_the_group_and_are_not_listed()
    {
        var team = await TeamAsync();
        await team.Member.Client.PostAsync($"/api/groups/{team.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await team.Member.Client.GetAsync($"/api/groups/{team.Group}")).StatusCode);
        var detail = await team.Admin.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{team.Group}");
        Assert.Equal(2, detail!.Members.Count);
        Assert.True(detail.SeeksMembers);
    }

    // --- Gruppeninfo -------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_admin_can_change_name_and_description()
    {
        var team = await TeamAsync();

        var response = await Edit(team.Admin.Client, team.Group, "  Neuer Name ", "  Neue Beschreibung ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == team.Group));
        Assert.Equal("Neuer Name", stored.Name);
        Assert.Equal("Neue Beschreibung", stored.Description);
    }

    [Fact]
    public async Task An_empty_description_clears_it()
    {
        var team = await TeamAsync();

        await Edit(team.Admin.Client, team.Group, "Name", "   ");

        var stored = await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == team.Group));
        Assert.Null(stored.Description);
    }

    [Theory]
    [InlineData("moderator")]
    [InlineData("member")]
    public async Task Moderators_and_members_cannot_change_the_group_info(string who)
    {
        var team = await TeamAsync();
        var client = who == "moderator" ? team.Moderator.Client : team.Member.Client;

        var response = await Edit(client, team.Group, "Gekapert");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Testgruppe", (await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == team.Group))).Name);
    }

    [Fact]
    public async Task Strangers_cannot_change_the_group_info_and_get_a_404()
    {
        var team = await TeamAsync();
        var (stranger, _) = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Edit(stranger, team.Group, "Gekapert")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task The_name_must_not_be_empty(string name)
    {
        var team = await TeamAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Edit(team.Admin.Client, team.Group, name)).StatusCode);
    }

    [Fact]
    public async Task Name_and_description_have_maximum_lengths()
    {
        var team = await TeamAsync();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Edit(team.Admin.Client, team.Group, new string('a', Group.NameMaxLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Edit(team.Admin.Client, team.Group, "Name", new string('b', Group.DescriptionMaxLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await Edit(team.Admin.Client, team.Group, new string('a', Group.NameMaxLength), new string('b', Group.DescriptionMaxLength))).StatusCode);
    }

    // --- Rollen ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_admin_can_appoint_and_remove_a_moderator()
    {
        var team = await TeamAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await SetRole(team.Admin.Client, team.Group, team.Member.UserId, "Moderator")).StatusCode);
        Assert.Equal(GroupRole.Moderator, await RoleOfAsync(team.Group, team.Member.UserId));

        Assert.Equal(HttpStatusCode.NoContent, (await SetRole(team.Admin.Client, team.Group, team.Member.UserId, "Member")).StatusCode);
        Assert.Equal(GroupRole.Member, await RoleOfAsync(team.Group, team.Member.UserId));
    }

    [Fact]
    public async Task Setting_the_same_role_again_is_fine_and_changes_nothing()
    {
        var team = await TeamAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await SetRole(team.Admin.Client, team.Group, team.Moderator.UserId, "Moderator")).StatusCode);

        Assert.Equal(GroupRole.Moderator, await RoleOfAsync(team.Group, team.Moderator.UserId));
    }

    [Fact]
    public async Task Nobody_can_be_made_admin_through_the_role_endpoint()
    {
        var team = await TeamAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SetRole(team.Admin.Client, team.Group, team.Member.UserId, "Admin")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetRole(team.Admin.Client, team.Group, team.Member.UserId, "Unfug")).StatusCode);
        Assert.Equal(GroupRole.Member, await RoleOfAsync(team.Group, team.Member.UserId));
    }

    [Fact]
    public async Task The_admin_cannot_change_their_own_role()
    {
        var team = await TeamAsync();

        var response = await SetRole(team.Admin.Client, team.Group, team.Admin.UserId, "Member");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(GroupRole.Admin, await RoleOfAsync(team.Group, team.Admin.UserId));
    }

    [Fact]
    public async Task Moderators_cannot_assign_roles_not_even_to_themselves_or_members()
    {
        var team = await TeamAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await SetRole(team.Moderator.Client, team.Group, team.Member.UserId, "Moderator")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SetRole(team.Moderator.Client, team.Group, team.Admin.UserId, "Member")).StatusCode);
        Assert.Equal(GroupRole.Member, await RoleOfAsync(team.Group, team.Member.UserId));
        Assert.Equal(GroupRole.Admin, await RoleOfAsync(team.Group, team.Admin.UserId));
    }

    [Fact]
    public async Task Members_cannot_promote_themselves()
    {
        var team = await TeamAsync();

        var response = await SetRole(team.Member.Client, team.Group, team.Member.UserId, "Moderator");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(GroupRole.Member, await RoleOfAsync(team.Group, team.Member.UserId));
    }

    [Fact]
    public async Task Roles_cannot_be_assigned_across_groups_or_to_people_who_left()
    {
        var team = await TeamAsync();
        var otherGroup = await AddGroupAsync();
        var (_, outsider) = await SignedInAsync();
        await AddMemberAsync(otherGroup, outsider, GroupRole.Member);
        await team.Member.Client.PostAsync($"/api/groups/{team.Group}/leave", null);

        // Ein Mitglied einer anderen Gruppe und jemand, der ausgetreten ist, sind für diese Gruppe nicht auffindbar.
        Assert.Equal(HttpStatusCode.NotFound, (await SetRole(team.Admin.Client, team.Group, outsider, "Moderator")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SetRole(team.Admin.Client, team.Group, team.Member.UserId, "Moderator")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SetRole(team.Admin.Client, team.Group, Guid.NewGuid(), "Moderator")).StatusCode);
    }

    [Fact]
    public async Task Strangers_cannot_assign_roles_and_get_a_404()
    {
        var team = await TeamAsync();
        var (stranger, _) = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await SetRole(stranger, team.Group, team.Member.UserId, "Moderator")).StatusCode);
    }

    [Fact]
    public async Task A_new_moderator_takes_over_when_the_admin_leaves()
    {
        var team = await TeamAsync();
        await SetRole(team.Admin.Client, team.Group, team.Member.UserId, "Moderator");

        await team.Admin.Client.PostAsync($"/api/groups/{team.Group}/leave", null);

        // Beide sind jetzt Moderatoren. Der dienstältere (hier der frühere Moderator) rückt auf.
        Assert.Equal(GroupRole.Admin, await RoleOfAsync(team.Group, team.Moderator.UserId));
        Assert.Equal(GroupRole.Moderator, await RoleOfAsync(team.Group, team.Member.UserId));
    }

    [Fact]
    public async Task Group_management_requires_authentication()
    {
        var team = await TeamAsync();
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Edit(anonymous, team.Group, "x")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SetRole(anonymous, team.Group, team.Member.UserId, "Moderator")).StatusCode);
    }
}
