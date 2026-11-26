using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups;
using Messenger.Application.Matching;
using Messenger.Application.Messaging;
using Messenger.Application.Safety;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Messaging;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Messaging;

/// <summary>Meldungen zu Nachrichten und die Markierung ruhiger Gruppen.</summary>
public sealed class MessageReportAndActivityTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
    private int _counter;

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private async Task<T> RunAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return new Person(client, auth.User.Id);
    }

    private Task<Guid> AddGroupAsync(string name = "Testgruppe", GroupStatus status = GroupStatus.Active, DateTime? lastActivity = null) =>
        RunAsync(async db =>
        {
            var group = new Group { Name = name, TargetSize = 8, CreatedAt = Start, LastActivityAt = lastActivity ?? Start, Status = status };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group.Id;
        });

    private Task AddMemberAsync(Guid group, Person person, GroupRole role = GroupRole.Member, GroupMemberStatus status = GroupMemberStatus.Active, int joinedMinutes = 0) =>
        RunAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = group, UserId = person.UserId, Role = role, Status = status, JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Gruppe mit Admin, zwei Mitgliedern und ihrem Chat.</summary>
    private async Task<(Guid Group, Guid Chat, Person Admin, Person A, Person B)> GroupAsync()
    {
        var group = await AddGroupAsync();
        var admin = await SignedInAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin);
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        var chat = (await a.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        return (group, chat, admin, a, b);
    }

    private static async Task<MessageDto> SendAsync(Person who, Guid conversation, string body)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{conversation}/messages", new SendMessageRequest(Guid.NewGuid(), body));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!;
    }

    private static Task<HttpResponseMessage> ReportMessage(Person who, Guid conversation, long seq, string reason = "Harassment", string? details = null) =>
        who.Client.PostAsJsonAsync($"/api/conversations/{conversation}/messages/{seq}/report", new ReportMemberRequest(reason, details));

    private static async Task<List<ReportDto>> ReportsAsync(Person moderator, Guid group) =>
        (await moderator.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{group}/reports"))!;

    // --- Nachricht melden --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_member_can_report_a_group_message_and_the_moderation_sees_the_text()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Das ist eine Beleidigung");

        var response = await ReportMessage(t.A, t.Chat, sent.Seq, "Harassment", "Das war nicht nett");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var report = Assert.Single(await ReportsAsync(t.Admin, t.Group));
        Assert.Equal(t.B.UserId, report.ReportedUserId);
        Assert.Equal("Das ist eine Beleidigung", report.MessageText);
        Assert.Equal("Group", report.MessageSource);
        Assert.Equal(sent.CreatedAt, report.MessageSentAt);
        Assert.Equal("Das war nicht nett", report.Details);
    }

    [Fact]
    public async Task The_text_is_a_copy_made_at_the_time_of_the_report()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Originaltext");
        await ReportMessage(t.A, t.Chat, sent.Seq);

        await RunAsync(async db =>
        {
            (await db.Messages.SingleAsync()).Body = "Nachträglich geändert";
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal("Originaltext", (await ReportsAsync(t.Admin, t.Group)).Single().MessageText);
    }

    [Fact]
    public async Task Reports_without_a_message_carry_no_message_fields()
    {
        var t = await GroupAsync();
        await t.A.Client.PostAsJsonAsync($"/api/groups/{t.Group}/members/{t.B.UserId}/report", new ReportMemberRequest("Spam", null));

        var report = Assert.Single(await ReportsAsync(t.Admin, t.Group));

        Assert.Null(report.MessageText);
        Assert.Null(report.MessageSource);
        Assert.Null(report.MessageSentAt);
    }

    [Fact]
    public async Task Own_messages_cannot_be_reported()
    {
        var t = await GroupAsync();
        var mine = await SendAsync(t.A, t.Chat, "Meine");

        Assert.Equal(HttpStatusCode.BadRequest, (await ReportMessage(t.A, t.Chat, mine.Seq)).StatusCode);
    }

    [Fact]
    public async Task Unknown_messages_and_strangers_get_a_404()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Hallo");
        var stranger = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await ReportMessage(t.A, t.Chat, 99)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReportMessage(stranger, t.Chat, sent.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReportMessage(t.A, Guid.NewGuid(), 1)).StatusCode);
    }

    [Fact]
    public async Task Messages_from_before_joining_cannot_be_reported()
    {
        var group = await AddGroupAsync();
        var early = await SignedInAsync();
        var late = await SignedInAsync();
        await AddMemberAsync(group, early, joinedMinutes: 0);
        await AddMemberAsync(group, late, joinedMinutes: 60);
        var chat = (await early.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        await RunAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = early.UserId, Seq = 1, ClientMessageId = Guid.NewGuid(), Body = "Alt", CreatedAt = Start.AddMinutes(5) });
            (await db.Conversations.SingleAsync()).LastSeq = 1;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(HttpStatusCode.NotFound, (await ReportMessage(late, chat, 1)).StatusCode);
    }

    [Fact]
    public async Task Someone_who_left_the_group_cannot_be_reported_for_an_old_message()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Bevor ich gehe");
        await t.B.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await ReportMessage(t.A, t.Chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task A_second_open_report_against_the_same_person_is_a_conflict_even_for_another_message()
    {
        var t = await GroupAsync();
        var first = await SendAsync(t.B, t.Chat, "Eins");
        var second = await SendAsync(t.B, t.Chat, "Zwei");
        await ReportMessage(t.A, t.Chat, first.Seq);

        Assert.Equal(HttpStatusCode.Conflict, (await ReportMessage(t.A, t.Chat, second.Seq)).StatusCode);
        Assert.Equal(1, await RunAsync(db => db.UserReports.CountAsync()));
    }

    [Fact]
    public async Task The_reported_person_learns_nothing_about_the_report()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Geheimer Auszug");
        await ReportMessage(t.A, t.Chat, sent.Seq, "Harassment", "Geheime Anmerkung");

        var history = await (await t.B.Client.GetAsync($"/api/conversations/{t.Chat}/messages")).Content.ReadAsStringAsync();
        var detail = await (await t.B.Client.GetAsync($"/api/groups/{t.Group}")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("Geheime Anmerkung", history + detail);
        Assert.DoesNotContain("Harassment", history + detail);
        Assert.Empty((await t.B.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
    }

    [Fact]
    public async Task Validation_and_authentication_apply_like_for_reports_about_people()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Hallo");

        Assert.Equal(HttpStatusCode.BadRequest, (await ReportMessage(t.A, t.Chat, sent.Seq, "Unfug")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await ReportMessage(t.A, t.Chat, sent.Seq, "Spam", new string('x', UserReport.DetailsMaxLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReportMessage(new Person(_factory.CreateClient(), Guid.Empty), t.Chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task The_moderator_can_decide_a_message_report_like_any_other()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Schlimmes");
        await ReportMessage(t.A, t.Chat, sent.Seq);
        var report = (await ReportsAsync(t.Admin, t.Group)).Single();

        var response = await t.Admin.Client.PostAsJsonAsync($"/api/groups/{t.Group}/reports/{report.Id}/decision", new DecideReportRequest("Warn", null));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var notice = Assert.Single((await t.B.Client.GetFromJsonAsync<List<ModerationNoticeDto>>("/api/notices"))!);
        Assert.Equal("Warning", notice.Type);
    }

    // --- Private Nachrichten melden ----------------------------------------------------------------------------

    private async Task<(Guid Group, Guid Chat, Person Admin, Person A, Person B)> PrivateAsync(string groupName = "Testgruppe")
    {
        var group = await AddGroupAsync(groupName);
        var admin = await SignedInAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin);
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        var response = await a.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(b.UserId));
        var chat = (await response.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        return (group, chat, admin, a, b);
    }

    [Fact]
    public async Task A_private_message_goes_to_the_moderation_of_the_shared_group_and_is_marked_as_private()
    {
        var t = await PrivateAsync();
        var sent = await SendAsync(t.B, t.Chat, "Private Beleidigung");

        var response = await ReportMessage(t.A, t.Chat, sent.Seq, "Harassment");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var report = Assert.Single(await ReportsAsync(t.Admin, t.Group));
        Assert.Equal("Direct", report.MessageSource);
        Assert.Equal("Private Beleidigung", report.MessageText);
        Assert.Equal(t.B.UserId, report.ReportedUserId);
    }

    [Fact]
    public async Task With_several_shared_groups_the_alphabetically_first_is_responsible()
    {
        var t = await PrivateAsync("Zebra");
        var alpha = await AddGroupAsync("Alpha");
        var alphaAdmin = await SignedInAsync();
        await AddMemberAsync(alpha, alphaAdmin, GroupRole.Admin);
        await AddMemberAsync(alpha, t.A);
        await AddMemberAsync(alpha, t.B);
        var sent = await SendAsync(t.B, t.Chat, "Hallo");

        await ReportMessage(t.A, t.Chat, sent.Seq);

        Assert.Single(await ReportsAsync(alphaAdmin, alpha));
        Assert.Empty(await ReportsAsync(t.Admin, t.Group));
    }

    [Fact]
    public async Task Without_a_shared_group_there_is_no_responsible_moderation()
    {
        var t = await PrivateAsync();
        var sent = await SendAsync(t.B, t.Chat, "Hallo");
        await t.B.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        var response = await ReportMessage(t.A, t.Chat, sent.Seq);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Moderation", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await RunAsync(db => db.UserReports.CountAsync()));
    }

    [Fact]
    public async Task Third_parties_cannot_report_a_private_message_they_cannot_read()
    {
        var t = await PrivateAsync();
        var sent = await SendAsync(t.B, t.Chat, "Nur für uns");

        Assert.Equal(HttpStatusCode.NotFound, (await ReportMessage(t.Admin, t.Chat, sent.Seq)).StatusCode);
    }

    // --- Ruhige Gruppen ----------------------------------------------------------------------------------------

    private async Task<int> MarkQuietAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IGroupActivityService>().MarkQuietGroupsAsync(CancellationToken.None);
    }

    private Task<GroupStatus> StatusOfAsync(Guid group) =>
        RunAsync(async db => (await db.Groups.SingleAsync(g => g.Id == group)).Status);

    [Fact]
    public async Task Groups_without_activity_for_the_configured_time_are_marked_quiet_and_recent_ones_are_not()
    {
        var quiet = await AddGroupAsync("Ruhig", lastActivity: DateTime.UtcNow.AddDays(-31));
        var recent = await AddGroupAsync("Aktiv", lastActivity: DateTime.UtcNow.AddDays(-29));

        var marked = await MarkQuietAsync();

        Assert.Equal(1, marked);
        Assert.Equal(GroupStatus.Inactive, await StatusOfAsync(quiet));
        Assert.Equal(GroupStatus.Active, await StatusOfAsync(recent));
    }

    [Fact]
    public async Task Marking_is_repeatable_and_leaves_archived_and_already_quiet_groups_alone()
    {
        var old = DateTime.UtcNow.AddDays(-90);
        var archived = await AddGroupAsync("Archiv", GroupStatus.Archived, old);
        var alreadyQuiet = await AddGroupAsync("Schon ruhig", GroupStatus.Inactive, old);
        var quiet = await AddGroupAsync("Neu ruhig", lastActivity: old);

        Assert.Equal(1, await MarkQuietAsync());
        Assert.Equal(0, await MarkQuietAsync());

        Assert.Equal(GroupStatus.Archived, await StatusOfAsync(archived));
        Assert.Equal(GroupStatus.Inactive, await StatusOfAsync(alreadyQuiet));
        Assert.Equal(GroupStatus.Inactive, await StatusOfAsync(quiet));
    }

    [Fact]
    public async Task A_message_wakes_a_group_that_was_marked_quiet_and_the_list_shows_the_state()
    {
        var group = await AddGroupAsync("Ruhig", lastActivity: DateTime.UtcNow.AddDays(-40));
        var person = await SignedInAsync();
        await AddMemberAsync(group, person);
        await MarkQuietAsync();
        var chat = (await person.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        Assert.True((await person.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!.Conversations.Single().IsQuiet);

        await SendAsync(person, chat, "Wir sind zurück");

        Assert.Equal(GroupStatus.Active, await StatusOfAsync(group));
        Assert.False((await person.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!.Conversations.Single().IsQuiet);
    }

    [Fact]
    public async Task The_quiet_marking_shows_in_my_groups()
    {
        var group = await AddGroupAsync("Ruhig", lastActivity: DateTime.UtcNow.AddDays(-40));
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        await MarkQuietAsync();

        var mine = await a.Client.GetFromJsonAsync<List<Messenger.Application.Groups.Dtos.GroupSummaryDto>>("/api/groups/mine");
        Assert.Equal("Inactive", mine!.Single().Status);
    }

    [Fact]
    public async Task The_matching_run_still_fills_a_quiet_group_and_wakes_it()
    {
        int[] creative = [Zeichnen, Musik, Fotografie];
        var group = await AddGroupAsync("Ruhig", lastActivity: DateTime.UtcNow.AddDays(-40));
        var members = new List<Person>();
        for (var i = 0; i < 3; i++)
        {
            var member = await SignedInAsync();
            await AddMemberAsync(group, member);
            await SeedProfileAsync(member.UserId, creative);
            members.Add(member);
        }

        await MarkQuietAsync();
        Assert.Equal(GroupStatus.Inactive, await StatusOfAsync(group));
        var newcomer = await SignedInAsync();
        await SeedProfileAsync(newcomer.UserId, creative);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
        }

        Assert.Equal(1, await RunAsync(db => db.GroupMembers.CountAsync(m => m.GroupId == group && m.UserId == newcomer.UserId)));
        Assert.Equal(GroupStatus.Active, await StatusOfAsync(group));
    }

    private Task SeedProfileAsync(Guid userId, int[] interests) =>
        RunAsync(async db =>
        {
            var number = ++_counter;
            db.UserInterests.AddRange(interests.Select(id => new UserInterest { UserId = userId, InterestId = id, CreatedAt = Start }));
            db.MatchingPreferences.Add(new MatchingPreference
            {
                UserId = userId, GroupSize = GroupSizePreference.Medium, AllowAssignments = true,
                OnboardingCompletedAt = Start.AddMinutes(number), UpdatedAt = Start,
            });
            await db.SaveChangesAsync();
            return 0;
        });
}
