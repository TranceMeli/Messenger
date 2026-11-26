using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
using Messenger.Application.Matching;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Groups;

/// <summary>Verlassen und Stummschalten über die HTTP-API gegen eine frische Datenbank je Test.</summary>
public sealed class GroupCommandTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
    private int _counter;

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Guid> AddGroupAsync()
    {
        var group = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
        await WithDbAsync(async db =>
        {
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return 0;
        });
        return group.Id;
    }

    private async Task AddMemberAsync(Guid groupId, Guid userId, GroupRole role, int joinedMinutes = 0)
    {
        await WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = groupId,
                UserId = userId,
                Role = role,
                Status = GroupMemberStatus.Active,
                JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });
    }

    private async Task<(HttpClient Client, Guid UserId)> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return (client, auth.User.Id);
    }

    private Task<HttpResponseMessage> Leave(HttpClient client, Guid group) => client.PostAsync($"/api/groups/{group}/leave", null);

    private Task<HttpResponseMessage> Mute(HttpClient client, Guid group, bool muted) =>
        client.PutAsJsonAsync($"/api/groups/{group}/mute", new SetMutedRequest(muted));

    private Task<List<GroupMember>> MembersAsync(Guid group) =>
        WithDbAsync(db => db.GroupMembers.Where(m => m.GroupId == group).ToListAsync());

    private async Task<GroupRole> RoleOfAsync(Guid group, Guid user) =>
        (await MembersAsync(group)).Single(m => m.UserId == user).Role;

    // --- Verlassen ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Leaving_marks_the_membership_as_left_and_records_it_in_the_history()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (_, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);
        await AddMemberAsync(group, other, GroupRole.Admin);

        var response = await Leave(client, group);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var member = (await MembersAsync(group)).Single(m => m.UserId == user);
        Assert.Equal(GroupMemberStatus.Left, member.Status);
        Assert.NotNull(member.LeftAt);
        var history = await WithDbAsync(db => db.GroupJoinHistory.Where(h => h.UserId == user).ToListAsync());
        Assert.Contains(history, h => h.GroupId == group && h.Event == GroupJoinEvent.Left);
    }

    [Fact]
    public async Task After_leaving_the_group_is_gone_from_my_groups_and_access_is_refused()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (_, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);
        await AddMemberAsync(group, other, GroupRole.Admin);

        await Leave(client, group);

        var mine = await client.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine");
        Assert.Empty(mine!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/groups/{group}/permissions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Mute(client, group, true)).StatusCode);
    }

    [Fact]
    public async Task Leaving_twice_is_a_404_the_second_time()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (_, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);
        await AddMemberAsync(group, other, GroupRole.Admin);

        Assert.Equal(HttpStatusCode.NoContent, (await Leave(client, group)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Leave(client, group)).StatusCode);
    }

    [Fact]
    public async Task Strangers_and_unknown_groups_cannot_leave_and_get_the_same_404()
    {
        var group = await AddGroupAsync();
        var (client, _) = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Leave(client, group)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Leave(client, Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task Leave_and_mute_require_authentication()
    {
        var group = await AddGroupAsync();
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Leave(anonymous, group)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Mute(anonymous, group, true)).StatusCode);
    }

    [Fact]
    public async Task Leaving_updates_the_activity_of_the_group()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (_, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);
        await AddMemberAsync(group, other, GroupRole.Admin);

        await Leave(client, group);

        var after = await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == group));
        Assert.True(after.LastActivityAt > Start);
    }

    [Fact]
    public async Task Two_simultaneous_leave_requests_succeed_exactly_once()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (_, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);
        await AddMemberAsync(group, other, GroupRole.Admin);

        var responses = await Task.WhenAll(Leave(client, group), Leave(client, group));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.NotFound));
        var history = await WithDbAsync(db => db.GroupJoinHistory.CountAsync(h => h.UserId == user && h.Event == GroupJoinEvent.Left));
        Assert.Equal(1, history);
    }

    // --- Nachfolge ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task When_the_admin_leaves_the_moderator_takes_over_even_if_a_member_has_been_there_longer()
    {
        var group = await AddGroupAsync();
        var (adminClient, admin) = await SignedInAsync();
        var (_, oldMember) = await SignedInAsync();
        var (_, moderator) = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin, 0);
        await AddMemberAsync(group, oldMember, GroupRole.Member, 1);
        await AddMemberAsync(group, moderator, GroupRole.Moderator, 5);

        await Leave(adminClient, group);

        Assert.Equal(GroupRole.Admin, await RoleOfAsync(group, moderator));
        Assert.Equal(GroupRole.Member, await RoleOfAsync(group, oldMember));
    }

    [Fact]
    public async Task Without_a_moderator_the_longest_standing_member_becomes_admin()
    {
        var group = await AddGroupAsync();
        var (adminClient, admin) = await SignedInAsync();
        var (_, newer) = await SignedInAsync();
        var (_, older) = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin, 0);
        await AddMemberAsync(group, newer, GroupRole.Member, 9);
        await AddMemberAsync(group, older, GroupRole.Member, 2);

        await Leave(adminClient, group);

        Assert.Equal(GroupRole.Admin, await RoleOfAsync(group, older));
        Assert.Equal(GroupRole.Member, await RoleOfAsync(group, newer));
    }

    [Fact]
    public async Task Among_several_moderators_the_longest_standing_one_succeeds()
    {
        var group = await AddGroupAsync();
        var (adminClient, admin) = await SignedInAsync();
        var (_, laterModerator) = await SignedInAsync();
        var (_, earlierModerator) = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin, 0);
        await AddMemberAsync(group, laterModerator, GroupRole.Moderator, 8);
        await AddMemberAsync(group, earlierModerator, GroupRole.Moderator, 3);

        await Leave(adminClient, group);

        Assert.Equal(GroupRole.Admin, await RoleOfAsync(group, earlierModerator));
        Assert.Equal(GroupRole.Moderator, await RoleOfAsync(group, laterModerator));
    }

    [Theory]
    [InlineData(GroupRole.Member)]
    [InlineData(GroupRole.Moderator)]
    public async Task When_someone_else_leaves_nobody_changes_role(GroupRole leaverRole)
    {
        var group = await AddGroupAsync();
        var (_, admin) = await SignedInAsync();
        var (leaverClient, leaver) = await SignedInAsync();
        var (_, member) = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin, 0);
        await AddMemberAsync(group, leaver, leaverRole, 1);
        await AddMemberAsync(group, member, GroupRole.Member, 2);

        await Leave(leaverClient, group);

        Assert.Equal(GroupRole.Admin, await RoleOfAsync(group, admin));
        Assert.Equal(GroupRole.Member, await RoleOfAsync(group, member));
    }

    [Fact]
    public async Task There_is_always_exactly_one_admin_among_the_remaining_members()
    {
        var group = await AddGroupAsync();
        var (adminClient, admin) = await SignedInAsync();
        var (_, a) = await SignedInAsync();
        var (_, b) = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin, 0);
        await AddMemberAsync(group, a, GroupRole.Member, 1);
        await AddMemberAsync(group, b, GroupRole.Member, 2);

        await Leave(adminClient, group);

        var active = (await MembersAsync(group)).Where(m => m.Status == GroupMemberStatus.Active).ToList();
        Assert.Equal(1, active.Count(m => m.Role == GroupRole.Admin));
    }

    // --- Archivierung ------------------------------------------------------------------------------------------

    [Fact]
    public async Task When_the_last_member_leaves_the_group_is_archived_not_deleted()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Admin);

        var response = await Leave(client, group);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == group));
        Assert.Equal(GroupStatus.Archived, stored.Status);
        Assert.Single(await MembersAsync(group));
    }

    [Fact]
    public async Task A_group_with_remaining_members_stays_active()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (_, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Admin);
        await AddMemberAsync(group, other, GroupRole.Member);

        await Leave(client, group);

        var stored = await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == group));
        Assert.Equal(GroupStatus.Active, stored.Status);
    }

    // --- Stummschalten -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Muting_is_stored_per_member_and_shown_in_my_groups()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        var (otherClient, other) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);
        await AddMemberAsync(group, other, GroupRole.Admin);

        var response = await Mute(client, group, true);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var mine = await client.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine");
        Assert.True(mine!.Single().IsMuted);
        var others = await otherClient.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine");
        Assert.False(others!.Single().IsMuted);
    }

    [Fact]
    public async Task Muting_can_be_undone_and_repeated_without_error()
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Member);

        Assert.Equal(HttpStatusCode.NoContent, (await Mute(client, group, true)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Mute(client, group, true)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Mute(client, group, false)).StatusCode);

        var mine = await client.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine");
        Assert.False(mine!.Single().IsMuted);
    }

    [Fact]
    public async Task Muting_a_group_you_are_not_in_is_a_404_and_changes_nothing()
    {
        var group = await AddGroupAsync();
        var (client, _) = await SignedInAsync();
        var (_, member) = await SignedInAsync();
        await AddMemberAsync(group, member, GroupRole.Member);

        Assert.Equal(HttpStatusCode.NotFound, (await Mute(client, group, true)).StatusCode);

        Assert.All(await MembersAsync(group), m => Assert.False(m.IsMuted));
    }

    // --- Zusammenspiel mit dem Matching -----------------------------------------------------------------------

    private async Task<Guid> AddWaitingUserAsync(int[] interests)
    {
        return await WithDbAsync(async db =>
        {
            var number = ++_counter;
            var user = new ApplicationUser { UserName = $"w{number}", Email = $"w{number}@example.test" };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.UserInterests.AddRange(interests.Select(id => new UserInterest { UserId = user.Id, InterestId = id, CreatedAt = Start }));
            db.MatchingPreferences.Add(new MatchingPreference
            {
                UserId = user.Id,
                GroupSize = GroupSizePreference.Medium,
                AllowAssignments = true,
                OnboardingCompletedAt = Start.AddMinutes(number),
                UpdatedAt = Start,
            });
            await db.SaveChangesAsync();
            return user.Id;
        });
    }

    private async Task RunMatchingAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Someone_who_left_is_not_put_back_into_a_group_by_later_matching_runs()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var users = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            users.Add(await AddWaitingUserAsync(interests));
        }

        await RunMatchingAsync();
        var group = (await WithDbAsync(db => db.Groups.SingleAsync())).Id;
        var leaver = users[3];

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var commands = scope.ServiceProvider.GetRequiredService<Messenger.Application.Groups.IGroupCommandService>();
            Assert.True((await commands.LeaveAsync(leaver, group, CancellationToken.None)).IsSuccess);
        }

        await RunMatchingAsync();
        await RunMatchingAsync();

        var active = await WithDbAsync(db => db.GroupMembers
            .Where(m => m.UserId == leaver && m.Status == GroupMemberStatus.Active).CountAsync());
        Assert.Equal(0, active);
    }

    // --- Zu kleine Gruppen -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task My_groups_flag_a_group_as_seeking_members_below_three_active_members(int members, bool seeks)
    {
        var group = await AddGroupAsync();
        var (client, user) = await SignedInAsync();
        await AddMemberAsync(group, user, GroupRole.Admin);
        for (var i = 1; i < members; i++)
        {
            var (_, other) = await SignedInAsync();
            await AddMemberAsync(group, other, GroupRole.Member);
        }

        var mine = await client.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine");

        Assert.Equal(seeks, mine!.Single().SeeksMembers);
    }

    [Fact]
    public async Task A_group_that_shrinks_below_three_starts_seeking_members()
    {
        var group = await AddGroupAsync();
        var (stay, stayer) = await SignedInAsync();
        var (leave, leaver) = await SignedInAsync();
        var (_, third) = await SignedInAsync();
        await AddMemberAsync(group, stayer, GroupRole.Admin);
        await AddMemberAsync(group, leaver, GroupRole.Member);
        await AddMemberAsync(group, third, GroupRole.Member);
        Assert.False((await stay.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine"))!.Single().SeeksMembers);

        await Leave(leave, group);

        Assert.True((await stay.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine"))!.Single().SeeksMembers);
    }

    [Fact]
    public async Task Understaffed_groups_are_filled_before_better_fitting_full_groups()
    {
        // Große Gruppe, die dem Neuen perfekt passt.
        int[] perfect = [Zeichnen, Musik, Fotografie];
        var bigMembers = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            bigMembers.Add(await AddWaitingUserAsync(perfect));
        }

        await RunMatchingAsync();
        var big = (await WithDbAsync(db => db.Groups.SingleAsync())).Id;

        // Kleine Gruppe mit zwei Mitgliedern, die etwas schlechter passt, aber über der Mindestschwelle liegt.
        var small = await AddGroupAsync();
        for (var i = 0; i < 2; i++)
        {
            var member = await AddWaitingUserAsync([Zeichnen, Musik, Programmierung]);
            await AddMemberAsync(small, member, i == 0 ? GroupRole.Admin : GroupRole.Member);
        }

        var newcomer = await AddWaitingUserAsync(perfect);
        await RunMatchingAsync();

        var joined = await WithDbAsync(db => db.GroupMembers.SingleAsync(m => m.UserId == newcomer));
        Assert.Equal(small, joined.GroupId);
        Assert.NotEqual(big, joined.GroupId);
    }

    [Fact]
    public async Task Without_an_understaffed_group_newcomers_still_go_to_the_best_fit()
    {
        int[] perfect = [Zeichnen, Musik, Fotografie];
        for (var i = 0; i < 4; i++)
        {
            await AddWaitingUserAsync(perfect);
        }

        await RunMatchingAsync();
        var big = (await WithDbAsync(db => db.Groups.SingleAsync())).Id;
        var newcomer = await AddWaitingUserAsync(perfect);

        await RunMatchingAsync();

        var joined = await WithDbAsync(db => db.GroupMembers.SingleAsync(m => m.UserId == newcomer));
        Assert.Equal(big, joined.GroupId);
    }

    [Fact]
    public async Task An_understaffed_group_does_not_take_someone_who_does_not_fit_it()
    {
        var small = await AddGroupAsync();
        for (var i = 0; i < 2; i++)
        {
            var member = await AddWaitingUserAsync([Gaming, Filme, Buecher]);
            await AddMemberAsync(small, member, i == 0 ? GroupRole.Admin : GroupRole.Member);
        }

        var stranger = await AddWaitingUserAsync([Zeichnen, Musik, Fotografie]);
        await RunMatchingAsync();

        Assert.Equal(0, await WithDbAsync(db => db.GroupMembers.CountAsync(m => m.UserId == stranger)));
    }

    [Fact]
    public async Task A_member_who_left_is_not_sent_back_into_the_group_even_though_it_seeks_members()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var users = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            users.Add(await AddWaitingUserAsync(interests));
        }

        await RunMatchingAsync();
        var group = (await WithDbAsync(db => db.Groups.SingleAsync())).Id;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var commands = scope.ServiceProvider.GetRequiredService<Messenger.Application.Groups.IGroupCommandService>();
            await commands.LeaveAsync(users[3], group, CancellationToken.None);
            await commands.LeaveAsync(users[2], group, CancellationToken.None);
        }

        await RunMatchingAsync();

        var active = await WithDbAsync(db => db.GroupMembers.CountAsync(m => m.GroupId == group && m.Status == GroupMemberStatus.Active));
        Assert.Equal(2, active);
    }

    [Fact]
    public async Task An_archived_group_receives_nobody_new()
    {
        var group = await AddGroupAsync();
        await WithDbAsync(async db =>
        {
            var g = await db.Groups.SingleAsync(x => x.Id == group);
            g.Status = GroupStatus.Archived;
            await db.SaveChangesAsync();
            return 0;
        });
        for (var i = 0; i < 2; i++)
        {
            await AddWaitingUserAsync([Zeichnen, Musik, Fotografie]);
        }

        await RunMatchingAsync();

        Assert.Empty(await MembersAsync(group));
    }
}
