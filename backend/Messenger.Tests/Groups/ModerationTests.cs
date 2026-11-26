using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
using Messenger.Application.Matching;
using Messenger.Application.Safety;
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

/// <summary>Meldungen ansehen und entscheiden, Hinweise für Betroffene, Protokoll, Wirkung im Matching.</summary>
public sealed class ModerationTests : IDisposable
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

    private Task AddMemberAsync(Guid groupId, Guid userId, GroupRole role, int joinedMinutes = 0) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = groupId, UserId = userId, Role = role, JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    private async Task<Person> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return new Person(client, auth.User.Id);
    }

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record Team(Guid Group, Person Admin, Person Moderator, Person Member, Person Other);

    /// <summary>Admin, Moderator und zwei Mitglieder. Das erste Mitglied meldet das zweite.</summary>
    private async Task<Team> TeamAsync()
    {
        var group = await AddGroupAsync();
        var admin = await SignedInAsync();
        var moderator = await SignedInAsync();
        var member = await SignedInAsync();
        var other = await SignedInAsync();
        await AddMemberAsync(group, admin.UserId, GroupRole.Admin, 0);
        await AddMemberAsync(group, moderator.UserId, GroupRole.Moderator, 1);
        await AddMemberAsync(group, member.UserId, GroupRole.Member, 2);
        await AddMemberAsync(group, other.UserId, GroupRole.Member, 3);
        return new Team(group, admin, moderator, member, other);
    }

    private static async Task<Guid> ReportAsync(Person reporter, Guid group, Person target, string reason = "Harassment", string? details = "Geheimer Text")
    {
        var response = await reporter.Client.PostAsJsonAsync(
            $"/api/groups/{group}/members/{target.UserId}/report", new ReportMemberRequest(reason, details));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return Guid.Empty;
    }

    private async Task<ReportDto> OpenReportAsync(Person viewer, Guid group, Guid targetUser)
    {
        var list = await viewer.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{group}/reports");
        return list!.First(r => r.ReportedUserId == targetUser && r.Status == "Open");
    }

    private static Task<HttpResponseMessage> Decide(Person who, Guid group, Guid report, string action, string? note = null) =>
        who.Client.PostAsJsonAsync($"/api/groups/{group}/reports/{report}/decision", new DecideReportRequest(action, note));

    private Task<List<ModerationAction>> ActionsAsync() => WithDbAsync(db => db.ModerationActions.ToListAsync());

    // --- Meldungen sehen ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Moderators_and_admins_see_the_reports_of_their_group()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other, "Spam", "Werbung");

        foreach (var viewer in new[] { t.Moderator, t.Admin })
        {
            var report = await OpenReportAsync(viewer, t.Group, t.Other.UserId);
            Assert.Equal("Spam", report.Reason);
            Assert.Equal("Werbung", report.Details);
            Assert.Equal("Testperson", report.ReporterName);
            Assert.Equal("Member", report.ReportedRole);
            Assert.True(report.CanAct);
        }
    }

    [Fact]
    public async Task Plain_members_cannot_see_reports()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);

        var response = await t.Member.Client.GetAsync($"/api/groups/{t.Group}/reports");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Strangers_get_a_404_for_reports_like_for_any_group_resource()
    {
        var t = await TeamAsync();
        var stranger = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/groups/{t.Group}/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/groups/{Guid.NewGuid()}/reports")).StatusCode);
    }

    [Fact]
    public async Task Moderators_of_another_group_see_nothing_here()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var otherGroup = await AddGroupAsync();
        var foreignModerator = await SignedInAsync();
        await AddMemberAsync(otherGroup, foreignModerator.UserId, GroupRole.Admin);

        Assert.Equal(HttpStatusCode.NotFound, (await foreignModerator.Client.GetAsync($"/api/groups/{t.Group}/reports")).StatusCode);
        var own = await foreignModerator.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{otherGroup}/reports");
        Assert.Empty(own!);
    }

    [Fact]
    public async Task Reports_require_authentication()
    {
        var t = await TeamAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync($"/api/groups/{t.Group}/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/notices")).StatusCode);
    }

    [Fact]
    public async Task A_moderator_cannot_act_against_an_admin_and_the_list_says_so()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Admin);

        var report = await OpenReportAsync(t.Moderator, t.Group, t.Admin.UserId);

        Assert.False(report.CanAct);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(t.Moderator, t.Group, report.Id, "Warn")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(t.Moderator, t.Group, report.Id, "Remove")).StatusCode);
    }

    // --- Entscheiden -------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_warning_closes_the_report_logs_the_action_and_keeps_the_member()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);

        var response = await Decide(t.Moderator, t.Group, report.Id, "Warn", "  Erste Verwarnung ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var action = Assert.Single(await ActionsAsync());
        Assert.Equal(ModerationActionType.Warning, action.Type);
        Assert.Equal(t.Moderator.UserId, action.ModeratorId);
        Assert.Equal(t.Other.UserId, action.TargetUserId);
        Assert.Equal("Erste Verwarnung", action.InternalNote);
        Assert.Equal(ReportStatus.Closed, (await WithDbAsync(db => db.UserReports.SingleAsync())).Status);
        Assert.Equal(GroupMemberStatus.Active,
            (await WithDbAsync(db => db.GroupMembers.SingleAsync(m => m.UserId == t.Other.UserId))).Status);
    }

    [Fact]
    public async Task A_removal_removes_the_member_records_history_and_keeps_all_data()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Admin, t.Group, t.Other.UserId);

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(t.Admin, t.Group, report.Id, "Remove")).StatusCode);

        var member = await WithDbAsync(db => db.GroupMembers.SingleAsync(m => m.UserId == t.Other.UserId));
        Assert.Equal(GroupMemberStatus.Removed, member.Status);
        Assert.NotNull(member.LeftAt);
        var history = await WithDbAsync(db => db.GroupJoinHistory.Where(h => h.UserId == t.Other.UserId).ToListAsync());
        Assert.Contains(history, h => h.Event == GroupJoinEvent.Removed && h.GroupId == t.Group);
        Assert.Equal(1, await WithDbAsync(db => db.UserReports.CountAsync()));
    }

    [Fact]
    public async Task A_removed_member_loses_access_and_the_group_disappears_from_their_groups()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Admin, t.Group, t.Other.UserId);
        await Decide(t.Admin, t.Group, report.Id, "Remove");

        Assert.Equal(HttpStatusCode.NotFound, (await t.Other.Client.GetAsync($"/api/groups/{t.Group}")).StatusCode);
        Assert.Empty((await t.Other.Client.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine"))!);
        var detail = await t.Admin.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{t.Group}");
        Assert.DoesNotContain(detail!.Members, m => m.UserId == t.Other.UserId);
    }

    [Fact]
    public async Task A_dismissal_closes_the_report_and_changes_nothing_else()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(t.Moderator, t.Group, report.Id, "Dismiss")).StatusCode);

        Assert.Equal(ModerationActionType.Dismissal, Assert.Single(await ActionsAsync()).Type);
        Assert.Equal(ReportStatus.Closed, (await WithDbAsync(db => db.UserReports.SingleAsync())).Status);
        Assert.Equal(GroupMemberStatus.Active,
            (await WithDbAsync(db => db.GroupMembers.SingleAsync(m => m.UserId == t.Other.UserId))).Status);
    }

    [Fact]
    public async Task A_decided_report_cannot_be_decided_again()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Dismiss");

        Assert.Equal(HttpStatusCode.Conflict, (await Decide(t.Admin, t.Group, report.Id, "Remove")).StatusCode);
        Assert.Single(await ActionsAsync());
    }

    [Fact]
    public async Task Two_simultaneous_decisions_succeed_exactly_once()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);

        var responses = await Task.WhenAll(Decide(t.Moderator, t.Group, report.Id, "Warn"), Decide(t.Admin, t.Group, report.Id, "Remove"));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await ActionsAsync());
    }

    [Fact]
    public async Task Plain_members_cannot_decide()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);

        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(t.Member, t.Group, report.Id, "Dismiss")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(t.Other, t.Group, report.Id, "Dismiss")).StatusCode);
        Assert.Empty(await ActionsAsync());
    }

    [Fact]
    public async Task Strangers_and_other_groups_cannot_decide_and_get_a_404()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        var otherGroup = await AddGroupAsync();
        var foreignAdmin = await SignedInAsync();
        await AddMemberAsync(otherGroup, foreignAdmin.UserId, GroupRole.Admin);

        Assert.Equal(HttpStatusCode.NotFound, (await Decide(foreignAdmin, t.Group, report.Id, "Remove")).StatusCode);
        // Eine Meldung aus einer anderen Gruppe lässt sich auch mit gültigem Recht in der eigenen nicht entscheiden.
        Assert.Equal(HttpStatusCode.NotFound, (await Decide(foreignAdmin, otherGroup, report.Id, "Remove")).StatusCode);
        Assert.Empty(await ActionsAsync());
    }

    [Fact]
    public async Task Unknown_reports_are_a_404()
    {
        var t = await TeamAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Decide(t.Admin, t.Group, Guid.NewGuid(), "Dismiss")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ban")]
    [InlineData("0")]
    public async Task The_decision_must_be_one_of_the_three(string action)
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);

        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(t.Moderator, t.Group, report.Id, action)).StatusCode);
    }

    [Fact]
    public async Task The_note_has_a_maximum_length()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);

        var response = await Decide(t.Moderator, t.Group, report.Id, "Dismiss", new string('x', ModerationAction.NoteMaxLength + 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_moderator_cannot_decide_a_report_they_filed_themselves()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Moderator, t.Group, t.Other);
        var report = await OpenReportAsync(t.Admin, t.Group, t.Other.UserId);

        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(t.Moderator, t.Group, report.Id, "Remove")).StatusCode);
        // Die Admin-Seite sieht die Meldung als bearbeitbar, die eigene Seite des Melders nicht.
        Assert.True(report.CanAct);
        Assert.False((await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId)).CanAct);
    }

    [Fact]
    public async Task A_moderator_cannot_decide_a_report_against_themselves()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Moderator);
        var report = await OpenReportAsync(t.Admin, t.Group, t.Moderator.UserId);

        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(t.Moderator, t.Group, report.Id, "Dismiss")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(t.Admin, t.Group, report.Id, "Warn")).StatusCode);
    }

    [Fact]
    public async Task Warning_or_removing_someone_who_already_left_is_a_conflict_but_the_report_can_be_dismissed()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await t.Other.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.Conflict, (await Decide(t.Moderator, t.Group, report.Id, "Remove")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Decide(t.Moderator, t.Group, report.Id, "Warn")).StatusCode);
        var listed = (await t.Moderator.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{t.Group}/reports"))!.Single();
        Assert.Null(listed.ReportedRole);
        Assert.False(listed.CanAct);
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(t.Moderator, t.Group, report.Id, "Dismiss")).StatusCode);
    }

    [Fact]
    public async Task Removing_someone_also_closes_their_other_open_reports_without_a_second_notice()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other, "Spam");
        await ReportAsync(t.Moderator, t.Group, t.Other, "Harassment");
        var report = await OpenReportAsync(t.Admin, t.Group, t.Other.UserId);

        await Decide(t.Admin, t.Group, report.Id, "Remove");

        Assert.All(await WithDbAsync(db => db.UserReports.ToListAsync()), r => Assert.Equal(ReportStatus.Closed, r.Status));
        Assert.Equal(2, (await ActionsAsync()).Count);
        Assert.Single(await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices") ?? []);
    }

    [Fact]
    public async Task After_a_decision_the_same_person_can_report_again()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Dismiss");

        await ReportAsync(t.Member, t.Group, t.Other);
    }

    [Fact]
    public async Task Open_reports_are_listed_before_decided_ones()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var first = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, first.Id, "Dismiss");
        await ReportAsync(t.Other, t.Group, t.Member);

        var list = await t.Moderator.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{t.Group}/reports");

        Assert.Equal(["Open", "Closed"], list!.Select(r => r.Status));
    }

    // --- Hinweise für Betroffene -------------------------------------------------------------------------------

    [Fact]
    public async Task The_warned_person_sees_the_decision_but_neither_reporter_nor_text_nor_note()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other, "Harassment", "Geheimer Text");
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Warn", "Interne Notiz");

        var response = await t.Other.Client.GetAsync("/api/notices");
        var json = await response.Content.ReadAsStringAsync();

        var notices = await response.Content.ReadFromJsonAsync<List<ModerationNoticeDto>>();
        var notice = Assert.Single(notices!);
        Assert.Equal("Warning", notice.Type);
        Assert.Equal("Testgruppe", notice.GroupName);
        Assert.DoesNotContain("Geheimer Text", json);
        Assert.DoesNotContain("Interne Notiz", json);
        Assert.DoesNotContain("Harassment", json);
        Assert.DoesNotContain(t.Member.UserId.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(t.Moderator.UserId.ToString(), json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_removed_person_gets_a_notice_with_the_group_name_even_without_access_to_the_group()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Admin, t.Group, t.Other.UserId);
        await Decide(t.Admin, t.Group, report.Id, "Remove");

        var notice = Assert.Single((await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);

        Assert.Equal("Removal", notice.Type);
        Assert.Equal("Testgruppe", notice.GroupName);
    }

    [Fact]
    public async Task A_dismissal_creates_no_notice_for_the_reported_person()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Dismiss");

        Assert.Empty((await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
    }

    [Fact]
    public async Task Notices_belong_to_the_affected_person_only()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Warn");

        Assert.Empty((await t.Member.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
        Assert.Empty((await t.Moderator.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
    }

    [Fact]
    public async Task A_notice_can_be_acknowledged_and_then_disappears()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Warn");
        var notice = Assert.Single((await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);

        Assert.Equal(HttpStatusCode.NoContent, (await t.Other.Client.PostAsync($"/api/notices/{notice.Id}/acknowledge", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await t.Other.Client.PostAsync($"/api/notices/{notice.Id}/acknowledge", null)).StatusCode);

        Assert.Empty((await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
        // Das Protokoll bleibt vollständig.
        Assert.Single(await ActionsAsync());
    }

    [Fact]
    public async Task Nobody_can_acknowledge_someone_elses_notice()
    {
        var t = await TeamAsync();
        await ReportAsync(t.Member, t.Group, t.Other);
        var report = await OpenReportAsync(t.Moderator, t.Group, t.Other.UserId);
        await Decide(t.Moderator, t.Group, report.Id, "Warn");
        var notice = Assert.Single((await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);

        Assert.Equal(HttpStatusCode.NotFound, (await t.Member.Client.PostAsync($"/api/notices/{notice.Id}/acknowledge", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await t.Other.Client.PostAsync($"/api/notices/{Guid.NewGuid()}/acknowledge", null)).StatusCode);
        Assert.Single((await t.Other.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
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

    [Fact]
    public async Task A_removed_person_is_never_assigned_to_that_group_again()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var users = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            users.Add(await AddWaitingUserAsync(interests));
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
        }

        var group = (await WithDbAsync(db => db.Groups.SingleAsync())).Id;
        var removed = users[3];
        await WithDbAsync(async db =>
        {
            var member = await db.GroupMembers.SingleAsync(m => m.UserId == removed);
            member.Status = GroupMemberStatus.Removed;
            member.LeftAt = Start;
            db.GroupJoinHistory.Add(new GroupJoinHistory
            {
                UserId = removed, GroupId = group, Event = GroupJoinEvent.Removed, OccurredAt = Start,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        for (var i = 0; i < 2; i++)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
        }

        Assert.Equal(0, await WithDbAsync(db => db.GroupMembers.CountAsync(m => m.UserId == removed && m.Status == GroupMemberStatus.Active)));
    }
}
