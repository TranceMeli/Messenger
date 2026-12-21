using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
using Messenger.Application.Safety;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Groups;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Groups;

/// <summary>
/// Das Moderationsteam der ganzen App (ADR-010): Es entscheidet Meldungen gegen Gruppen-Admins, die in der Gruppe
/// niemand entscheiden kann. Wer dazugehört, steht in der Konfiguration, nie in der Hand der Nutzer.
/// </summary>
public sealed class AppModerationTests : IDisposable
{
    private const string TeamEmail = "app-team@example.test";
    private readonly ApiFactory _factory = new ConfiguredApiFactory(new ApiFactory.AccountSettings(Moderator: TeamEmail));
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private sealed record Person(HttpClient Client, Guid UserId, bool IsAppModerator);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync(string? email = null)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email ?? TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return new Person(client, auth.User.Id, auth.User.IsAppModerator);
    }

    private sealed record Scene(Guid Group, Person Admin, Person Moderator, Person Member, Person Reporter, Person Team);

    /// <summary>Eine Gruppe mit Admin, Moderator und zwei Mitgliedern. Ein Mitglied meldet den Admin.</summary>
    private async Task<Scene> SceneAsync()
    {
        var group = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
        await WithDbAsync(async db =>
        {
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return 0;
        });
        var admin = await SignedInAsync();
        var moderator = await SignedInAsync();
        var member = await SignedInAsync();
        var reporter = await SignedInAsync();
        var team = await SignedInAsync(TeamEmail);
        await WithDbAsync(async db =>
        {
            db.GroupMembers.AddRange(
                new GroupMember { GroupId = group.Id, UserId = admin.UserId, Role = GroupRole.Admin, JoinedAt = Start },
                new GroupMember { GroupId = group.Id, UserId = moderator.UserId, Role = GroupRole.Moderator, JoinedAt = Start.AddMinutes(1) },
                new GroupMember { GroupId = group.Id, UserId = member.UserId, Role = GroupRole.Member, JoinedAt = Start.AddMinutes(2) },
                new GroupMember { GroupId = group.Id, UserId = reporter.UserId, Role = GroupRole.Member, JoinedAt = Start.AddMinutes(3) });
            await db.SaveChangesAsync();
            return 0;
        });
        var report = await reporter.Client.PostAsJsonAsync(
            $"/api/groups/{group.Id}/members/{admin.UserId}/report", new ReportMemberRequest("Harassment", "Beleidigt andere"));
        Assert.Equal(HttpStatusCode.NoContent, report.StatusCode);
        return new Scene(group.Id, admin, moderator, member, reporter, team);
    }

    private static async Task<List<AppReportDto>> QueueAsync(Person who) =>
        (await who.Client.GetFromJsonAsync<List<AppReportDto>>("/api/moderation/app-reports"))!;

    private static Task<HttpResponseMessage> Decide(Person who, Guid report, string action, string? note = null) =>
        who.Client.PostAsJsonAsync($"/api/moderation/app-reports/{report}/decision", new DecideReportRequest(action, note));

    // --- Wer dazugehört ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_the_configured_address_belongs_to_the_team_and_the_session_says_so()
    {
        var team = await SignedInAsync(TeamEmail);
        var normal = await SignedInAsync();

        Assert.True(team.IsAppModerator);
        Assert.False(normal.IsAppModerator);
    }

    [Fact]
    public async Task The_address_is_matched_without_regard_to_case()
    {
        var team = await SignedInAsync(TeamEmail.ToUpperInvariant());

        Assert.True(team.IsAppModerator);
    }

    [Fact]
    public async Task Nobody_can_make_themselves_part_of_the_team()
    {
        var normal = await SignedInAsync();
        var profile = await normal.Client.PutAsJsonAsync("/api/profile/me", new
        {
            displayName = "Ich", bio = (string?)null, language = "de", timeZone = "Europe/Berlin",
            showBio = true, showLanguageAndTimeZone = false, showLastSeen = false, isAppModerator = true,
        });

        Assert.True(profile.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await normal.Client.GetAsync("/api/moderation/app-reports")).StatusCode);
    }

    // --- Die Warteschlange ---------------------------------------------------------------------------------------

    [Fact]
    public async Task The_team_sees_reports_against_group_admins_with_the_group()
    {
        var s = await SceneAsync();

        var queue = await QueueAsync(s.Team);

        var report = Assert.Single(queue);
        Assert.Equal(s.Group, report.GroupId);
        Assert.Equal("Testgruppe", report.GroupName);
        Assert.Equal(s.Admin.UserId, report.ReportedUserId);
        Assert.Equal("Admin", report.ReportedRole);
        Assert.Equal("Beleidigt andere", report.Details);
        Assert.True(report.CanAct);
    }

    [Fact]
    public async Task Reports_against_ordinary_members_stay_with_the_group_and_out_of_the_queue()
    {
        var s = await SceneAsync();
        await s.Reporter.Client.PostAsJsonAsync($"/api/groups/{s.Group}/members/{s.Member.UserId}/report", new ReportMemberRequest("Spam", null));

        var queue = await QueueAsync(s.Team);

        Assert.All(queue, r => Assert.Equal(s.Admin.UserId, r.ReportedUserId));
    }

    [Fact]
    public async Task Everyone_else_gets_a_404_for_the_queue_and_for_decisions()
    {
        var s = await SceneAsync();
        var id = (await QueueAsync(s.Team)).Single().Id;

        foreach (var outsider in new[] { s.Admin, s.Moderator, s.Member, s.Reporter })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.Client.GetAsync("/api/moderation/app-reports")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Decide(outsider, id, "Dismiss")).StatusCode);
        }

        var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/moderation/app-reports")).StatusCode);
    }

    [Fact]
    public async Task Group_admins_and_moderators_still_cannot_decide_a_report_against_an_admin()
    {
        var s = await SceneAsync();
        var inGroup = (await s.Moderator.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{s.Group}/reports"))!.Single();

        Assert.False(inGroup.CanAct);
        var response = await s.Moderator.Client.PostAsJsonAsync(
            $"/api/groups/{s.Group}/reports/{inGroup.Id}/decision", new DecideReportRequest("Warn", null));
        Assert.False(response.IsSuccessStatusCode);
    }

    // --- Entscheiden ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Warning_gives_the_admin_a_notice_and_closes_the_report()
    {
        var s = await SceneAsync();
        var id = (await QueueAsync(s.Team)).Single().Id;

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(s.Team, id, "Warn", "Erste Verwarnung")).StatusCode);

        var notices = await s.Admin.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices");
        Assert.Equal("Warning", Assert.Single(notices!).Type);
        Assert.Equal("Closed", (await QueueAsync(s.Team)).Single().Status);
        var action = Assert.Single(await WithDbAsync(db => db.ModerationActions.ToListAsync()));
        Assert.Equal(s.Team.UserId, action.ModeratorId);
        Assert.Equal("Erste Verwarnung", action.InternalNote);
    }

    [Fact]
    public async Task Dismissing_closes_the_report_and_tells_nobody()
    {
        var s = await SceneAsync();
        var id = (await QueueAsync(s.Team)).Single().Id;

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(s.Team, id, "Dismiss")).StatusCode);

        Assert.Empty((await s.Admin.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
        Assert.Equal("Closed", (await QueueAsync(s.Team)).Single().Status);
    }

    [Fact]
    public async Task Removing_an_admin_hands_the_role_to_the_moderator_so_the_group_is_never_without_an_admin()
    {
        var s = await SceneAsync();
        var id = (await QueueAsync(s.Team)).Single().Id;

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(s.Team, id, "Remove")).StatusCode);

        var members = await WithDbAsync(db => db.GroupMembers.Where(m => m.GroupId == s.Group).ToListAsync());
        Assert.Equal(GroupMemberStatus.Removed, members.Single(m => m.UserId == s.Admin.UserId).Status);
        Assert.Equal(GroupRole.Admin, members.Single(m => m.UserId == s.Moderator.UserId).Role);
        Assert.Single(members, m => m.Status == GroupMemberStatus.Active && m.Role == GroupRole.Admin);
        var notices = await s.Admin.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices");
        Assert.Equal("Removal", Assert.Single(notices!).Type);
    }

    [Fact]
    public async Task A_report_cannot_be_decided_twice()
    {
        var s = await SceneAsync();
        var id = (await QueueAsync(s.Team)).Single().Id;
        await Decide(s.Team, id, "Dismiss");

        var again = await Decide(s.Team, id, "Warn");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task A_team_member_involved_in_the_report_does_not_decide_it()
    {
        var s = await SceneAsync();
        // Das Teammitglied ist selbst Admin einer Gruppe und wird gemeldet.
        var group = new Group { Name = "Teamgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
        await WithDbAsync(async db =>
        {
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            db.GroupMembers.AddRange(
                new GroupMember { GroupId = group.Id, UserId = s.Team.UserId, Role = GroupRole.Admin, JoinedAt = Start },
                new GroupMember { GroupId = group.Id, UserId = s.Member.UserId, Role = GroupRole.Member, JoinedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });
        await s.Member.Client.PostAsJsonAsync($"/api/groups/{group.Id}/members/{s.Team.UserId}/report", new ReportMemberRequest("Spam", null));
        var own = (await QueueAsync(s.Team)).Single(r => r.ReportedUserId == s.Team.UserId);

        Assert.False(own.CanAct);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(s.Team, own.Id, "Dismiss")).StatusCode);
    }

    [Fact]
    public async Task An_unknown_report_is_not_found()
    {
        var s = await SceneAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Decide(s.Team, Guid.NewGuid(), "Dismiss")).StatusCode);
    }

    [Fact]
    public async Task An_unknown_decision_is_a_validation_error()
    {
        var s = await SceneAsync();
        var id = (await QueueAsync(s.Team)).Single().Id;

        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(s.Team, id, "Ban")).StatusCode);
    }
}
