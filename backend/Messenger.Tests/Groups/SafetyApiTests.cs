using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Matching;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Groups;

/// <summary>Blockieren und Melden über die HTTP-API, plus die Wirkung der Blockade im Matching-Lauf.</summary>
public sealed class SafetyApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
    private int _counter;

    public void Dispose() => _factory.Dispose();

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

    private Task AddMemberAsync(Guid groupId, Guid userId, GroupRole role = GroupRole.Member) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId, Role = role, JoinedAt = Start });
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

    private static Task<HttpResponseMessage> Block(HttpClient c, Guid target) => c.PutAsync($"/api/blocks/{target}", null);
    private static Task<HttpResponseMessage> Unblock(HttpClient c, Guid target) => c.DeleteAsync($"/api/blocks/{target}");

    private static Task<HttpResponseMessage> Report(HttpClient c, Guid group, Guid target, string reason = "Harassment", string? details = null) =>
        c.PostAsJsonAsync($"/api/groups/{group}/members/{target}/report", new ReportMemberRequest(reason, details));

    private async Task<(Guid Group, (HttpClient Client, Guid UserId) A, (HttpClient Client, Guid UserId) B)> PairInGroupAsync()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, a.UserId, GroupRole.Admin);
        await AddMemberAsync(group, b.UserId);
        return (group, a, b);
    }

    // --- Blockieren --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_member_can_block_another_member_and_sees_them_in_the_list()
    {
        var (_, a, b) = await PairInGroupAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await Block(a.Client, b.UserId)).StatusCode);

        var list = await a.Client.GetFromJsonAsync<List<BlockedUserDto>>("/api/blocks");
        var entry = Assert.Single(list!);
        Assert.Equal(b.UserId, entry.UserId);
        Assert.Equal("Testperson", entry.DisplayName);
    }

    [Fact]
    public async Task Blocking_is_private_the_other_person_sees_nothing()
    {
        var (_, a, b) = await PairInGroupAsync();
        await Block(a.Client, b.UserId);

        var theirs = await b.Client.GetFromJsonAsync<List<BlockedUserDto>>("/api/blocks");

        Assert.Empty(theirs!);
    }

    [Fact]
    public async Task Blocking_twice_is_fine_and_creates_one_entry()
    {
        var (_, a, b) = await PairInGroupAsync();

        await Block(a.Client, b.UserId);
        Assert.Equal(HttpStatusCode.NoContent, (await Block(a.Client, b.UserId)).StatusCode);

        Assert.Equal(1, await WithDbAsync(db => db.UserBlocks.CountAsync()));
    }

    [Fact]
    public async Task You_cannot_block_yourself()
    {
        var (_, a, _) = await PairInGroupAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Block(a.Client, a.UserId)).StatusCode);
    }

    [Fact]
    public async Task You_cannot_block_people_you_do_not_share_a_group_with_and_get_no_hint_who_exists()
    {
        var (_, a, _) = await PairInGroupAsync();
        var stranger = await SignedInAsync();

        var existing = await Block(a.Client, stranger.UserId);
        var unknown = await Block(a.Client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, existing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(0, await WithDbAsync(db => db.UserBlocks.CountAsync()));
    }

    [Fact]
    public async Task A_block_can_be_lifted_and_lifting_twice_is_fine()
    {
        var (_, a, b) = await PairInGroupAsync();
        await Block(a.Client, b.UserId);

        Assert.Equal(HttpStatusCode.NoContent, (await Unblock(a.Client, b.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Unblock(a.Client, b.UserId)).StatusCode);

        Assert.Empty((await a.Client.GetFromJsonAsync<List<BlockedUserDto>>("/api/blocks"))!);
    }

    [Fact]
    public async Task Only_the_blocker_can_lift_a_block()
    {
        var (_, a, b) = await PairInGroupAsync();
        await Block(a.Client, b.UserId);

        await Unblock(b.Client, a.UserId);

        Assert.Equal(1, await WithDbAsync(db => db.UserBlocks.CountAsync()));
    }

    [Fact]
    public async Task A_block_stays_after_the_two_stopped_sharing_a_group()
    {
        var (group, a, b) = await PairInGroupAsync();
        await Block(a.Client, b.UserId);
        await b.Client.PostAsync($"/api/groups/{group}/leave", null);

        var list = await a.Client.GetFromJsonAsync<List<BlockedUserDto>>("/api/blocks");

        Assert.Single(list!);
        // Aufheben geht auch ohne gemeinsame Gruppe.
        Assert.Equal(HttpStatusCode.NoContent, (await Unblock(a.Client, b.UserId)).StatusCode);
    }

    [Fact]
    public async Task Blocking_endpoints_require_authentication()
    {
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/blocks")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Block(anonymous, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Unblock(anonymous, Guid.NewGuid())).StatusCode);
    }

    // --- Melden ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_member_can_report_another_member_with_a_reason()
    {
        var (group, a, b) = await PairInGroupAsync();

        var response = await Report(a.Client, group, b.UserId, "Spam", "  Schickt dauernd Werbung  ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var report = await WithDbAsync(db => db.UserReports.SingleAsync());
        Assert.Equal(a.UserId, report.ReporterId);
        Assert.Equal(b.UserId, report.ReportedUserId);
        Assert.Equal(group, report.GroupId);
        Assert.Equal(ReportReason.Spam, report.Reason);
        Assert.Equal("Schickt dauernd Werbung", report.Details);
        Assert.Equal(ReportStatus.Open, report.Status);
    }

    [Fact]
    public async Task The_details_are_optional()
    {
        var (group, a, b) = await PairInGroupAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await Report(a.Client, group, b.UserId, "Other", "   ")).StatusCode);

        Assert.Null((await WithDbAsync(db => db.UserReports.SingleAsync())).Details);
    }

    [Fact]
    public async Task A_second_open_report_against_the_same_person_in_the_same_group_is_a_conflict()
    {
        var (group, a, b) = await PairInGroupAsync();
        await Report(a.Client, group, b.UserId);

        var again = await Report(a.Client, group, b.UserId, "Spam");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await WithDbAsync(db => db.UserReports.CountAsync()));
    }

    [Fact]
    public async Task Parallel_duplicate_reports_create_exactly_one()
    {
        var (group, a, b) = await PairInGroupAsync();

        var responses = await Task.WhenAll(Report(a.Client, group, b.UserId), Report(a.Client, group, b.UserId));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, await WithDbAsync(db => db.UserReports.CountAsync()));
    }

    [Fact]
    public async Task A_new_report_is_possible_once_the_first_is_decided()
    {
        var (group, a, b) = await PairInGroupAsync();
        await Report(a.Client, group, b.UserId);
        await WithDbAsync(async db =>
        {
            (await db.UserReports.SingleAsync()).Status = ReportStatus.Closed;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(HttpStatusCode.NoContent, (await Report(a.Client, group, b.UserId)).StatusCode);
    }

    [Fact]
    public async Task Different_reporters_can_each_report_the_same_person()
    {
        var (group, a, b) = await PairInGroupAsync();
        var c = await SignedInAsync();
        await AddMemberAsync(group, c.UserId);

        Assert.Equal(HttpStatusCode.NoContent, (await Report(a.Client, group, b.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Report(c.Client, group, b.UserId)).StatusCode);
    }

    [Fact]
    public async Task You_cannot_report_yourself()
    {
        var (group, a, _) = await PairInGroupAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Report(a.Client, group, a.UserId)).StatusCode);
    }

    [Fact]
    public async Task Outsiders_cannot_report_and_learn_nothing_about_the_group()
    {
        var (group, _, b) = await PairInGroupAsync();
        var outsider = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Report(outsider.Client, group, b.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Report(outsider.Client, Guid.NewGuid(), b.UserId)).StatusCode);
    }

    [Fact]
    public async Task People_who_are_not_in_the_group_cannot_be_reported_there()
    {
        var (group, a, _) = await PairInGroupAsync();
        var elsewhere = await SignedInAsync();
        var otherGroup = await AddGroupAsync();
        await AddMemberAsync(otherGroup, elsewhere.UserId);

        Assert.Equal(HttpStatusCode.NotFound, (await Report(a.Client, group, elsewhere.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Report(a.Client, group, Guid.NewGuid())).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Unfug")]
    [InlineData("99")]
    public async Task The_reason_must_be_one_of_the_categories(string reason)
    {
        var (group, a, b) = await PairInGroupAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Report(a.Client, group, b.UserId, reason)).StatusCode);
    }

    [Fact]
    public async Task The_details_have_a_maximum_length()
    {
        var (group, a, b) = await PairInGroupAsync();

        var tooLong = await Report(a.Client, group, b.UserId, "Spam", new string('x', UserReport.DetailsMaxLength + 1));
        var maximum = await Report(a.Client, group, b.UserId, "Spam", new string('x', UserReport.DetailsMaxLength));

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, maximum.StatusCode);
    }

    [Fact]
    public async Task Reporting_requires_authentication()
    {
        var (group, _, b) = await PairInGroupAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Report(_factory.CreateClient(), group, b.UserId)).StatusCode);
    }

    [Fact]
    public async Task The_reported_person_cannot_see_the_report_anywhere_in_the_group_detail()
    {
        var (group, a, b) = await PairInGroupAsync();
        await Report(a.Client, group, b.UserId, "Harassment", "Geheimer Wortlaut");

        var json = await (await b.Client.GetAsync($"/api/groups/{group}")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("Geheimer Wortlaut", json);
        // „ReportMember“ steht als eigenes Recht in der Liste. Von der Meldung selbst darf nichts auftauchen.
        Assert.DoesNotContain("Harassment", json);    }

    [Fact]
    public async Task Reports_are_limited_per_user()
    {
        // Das Limit liegt in der Testumgebung bei 10 pro Stunde. Die Meldungen gehen an verschiedene Personen.
        var group = await AddGroupAsync();
        var reporter = await SignedInAsync();
        await AddMemberAsync(group, reporter.UserId);
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
        {
            var target = await SignedInAsync();
            await AddMemberAsync(group, target.UserId);
            statuses.Add((await Report(reporter.Client, group, target.UserId)).StatusCode);
        }

        Assert.Equal(10, statuses.Count(s => s == HttpStatusCode.NoContent));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task The_report_limit_is_per_user_not_shared_between_users()
    {
        var group = await AddGroupAsync();
        var first = await SignedInAsync();
        var second = await SignedInAsync();
        await AddMemberAsync(group, first.UserId);
        await AddMemberAsync(group, second.UserId);
        for (var i = 0; i < 10; i++)
        {
            var target = await SignedInAsync();
            await AddMemberAsync(group, target.UserId);
            await Report(first.Client, group, target.UserId);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await Report(second.Client, group, first.UserId)).StatusCode);
    }

    // --- Wirkung im Matching -----------------------------------------------------------------------------------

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

    private Task BlockInDbAsync(Guid blocker, Guid blocked) =>
        WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = blocker, BlockedUserId = blocked, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    [Fact]
    public async Task The_matching_run_does_not_form_a_group_that_would_contain_a_blocked_pair()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var users = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            users.Add(await AddWaitingUserAsync(interests));
        }

        await BlockInDbAsync(users[0], users[1]);

        await RunMatchingAsync();

        Assert.Equal(0, await WithDbAsync(db => db.Groups.CountAsync()));
    }

    [Fact]
    public async Task A_group_forms_once_there_are_enough_people_without_conflicts()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var users = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            users.Add(await AddWaitingUserAsync(interests));
        }

        await BlockInDbAsync(users[0], users[1]);

        await RunMatchingAsync();

        var members = await WithDbAsync(db => db.GroupMembers.Where(m => m.Status == GroupMemberStatus.Active).ToListAsync());
        Assert.Equal(4, members.Count);
        Assert.False(members.Any(m => m.UserId == users[0]) && members.Any(m => m.UserId == users[1]));
    }

    [Fact]
    public async Task Someone_is_not_added_to_an_existing_group_with_a_person_who_blocked_them()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var users = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            users.Add(await AddWaitingUserAsync(interests));
        }

        await RunMatchingAsync();
        Assert.Equal(1, await WithDbAsync(db => db.Groups.CountAsync()));

        var newcomer = await AddWaitingUserAsync(interests);
        await BlockInDbAsync(users[2], newcomer);

        await RunMatchingAsync();

        Assert.Equal(0, await WithDbAsync(db => db.GroupMembers.CountAsync(m => m.UserId == newcomer)));
    }
}
