using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Messaging;
using Messenger.Application.Safety;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Nachrichten bearbeiten und für alle löschen (ADR-007, Schritt 1).</summary>
public sealed class MessageEditDeleteTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private sealed record Setup(Guid Group, Guid Chat, Person Admin, Person Moderator, Person B, Person C);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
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

    private Task AddMemberAsync(Guid group, Person person, GroupRole role, int joinedMinutes = 0, GroupMemberStatus status = GroupMemberStatus.Active) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = group, UserId = person.UserId, Role = role, Status = status, JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Gruppe mit einem Admin, einem Moderator und zwei Mitgliedern, samt Chat.</summary>
    private async Task<Setup> GroupAsync()
    {
        var group = await WithDbAsync(async db =>
        {
            var g = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(g);
            await db.SaveChangesAsync();
            return g.Id;
        });
        var admin = await SignedInAsync();
        var moderator = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        await AddMemberAsync(group, admin, GroupRole.Admin);
        await AddMemberAsync(group, moderator, GroupRole.Moderator);
        await AddMemberAsync(group, b, GroupRole.Member);
        await AddMemberAsync(group, c, GroupRole.Member);
        var chat = (await admin.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        return new Setup(group, chat, admin, moderator, b, c);
    }

    private static async Task<MessageDto> SendAsync(Person who, Guid chat, string text)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!;
    }

    private static Task<HttpResponseMessage> Edit(Person who, Guid chat, long seq, string text) =>
        who.Client.PutAsJsonAsync($"/api/conversations/{chat}/messages/{seq}", new EditMessageRequest(text));

    private static Task<HttpResponseMessage> Delete(Person who, Guid chat, long seq) =>
        who.Client.DeleteAsync($"/api/conversations/{chat}/messages/{seq}");

    private static async Task<MessageDto> FindAsync(Person viewer, Guid chat, long seq)
    {
        var page = (await viewer.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{chat}/messages"))!;
        return page.Messages.Single(m => m.Seq == seq);
    }

    private Task AgeMessageAsync(Guid chat, long seq, TimeSpan by) =>
        WithDbAsync(async db =>
        {
            var message = await db.Messages.SingleAsync(m => m.ConversationId == chat && m.Seq == seq);
            message.CreatedAt -= by;
            await db.SaveChangesAsync();
            return 0;
        });

    private Task<Message> StoredAsync(Guid chat, long seq) =>
        WithDbAsync(db => db.Messages.AsNoTracking().SingleAsync(m => m.ConversationId == chat && m.Seq == seq));

    // --- Bearbeiten --------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_sender_can_edit_and_everyone_sees_the_new_text_with_a_mark()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Treffen um 18 Uhr");

        var response = await Edit(t.B, t.Chat, sent.Seq, "  Treffen um 19 Uhr  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = (await response.Content.ReadFromJsonAsync<MessageDto>())!;
        Assert.Equal("Treffen um 19 Uhr", edited.Body);
        Assert.NotNull(edited.EditedAt);
        var seen = await FindAsync(t.C, t.Chat, sent.Seq);
        Assert.Equal("Treffen um 19 Uhr", seen.Body);
        Assert.NotNull(seen.EditedAt);
        Assert.Equal(sent.Seq, seen.Seq);
    }

    [Fact]
    public async Task Editing_with_the_same_text_does_not_add_the_mark()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Unverändert");

        var response = await Edit(t.B, t.Chat, sent.Seq, "Unverändert ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await FindAsync(t.C, t.Chat, sent.Seq)).EditedAt);
    }

    [Fact]
    public async Task Others_cannot_edit_a_message_not_even_moderators()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Mein Text");

        Assert.Equal(HttpStatusCode.Forbidden, (await Edit(t.C, t.Chat, sent.Seq, "Geändert")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Edit(t.Moderator, t.Chat, sent.Seq, "Geändert")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Edit(t.Admin, t.Chat, sent.Seq, "Geändert")).StatusCode);
        Assert.Equal("Mein Text", (await StoredAsync(t.Chat, sent.Seq)).Body);
    }

    [Fact]
    public async Task Editing_is_refused_after_the_window_has_closed()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Zu alt");
        await AgeMessageAsync(t.Chat, sent.Seq, TimeSpan.FromMinutes(16));

        var response = await Edit(t.B, t.Chat, sent.Seq, "Neu");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("15 Minuten", await response.Content.ReadAsStringAsync());
        Assert.Equal("Zu alt", (await StoredAsync(t.Chat, sent.Seq)).Body);
    }

    [Fact]
    public async Task Editing_is_still_possible_just_inside_the_window()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Knapp");
        await AgeMessageAsync(t.Chat, sent.Seq, TimeSpan.FromMinutes(14));

        Assert.Equal(HttpStatusCode.OK, (await Edit(t.B, t.Chat, sent.Seq, "Knapp, aber rechtzeitig")).StatusCode);
    }

    [Fact]
    public async Task A_deleted_message_cannot_be_edited()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Weg damit");
        await Delete(t.B, t.Chat, sent.Seq);

        Assert.Equal(HttpStatusCode.Conflict, (await Edit(t.B, t.Chat, sent.Seq, "Doch nicht")).StatusCode);
        Assert.Equal(string.Empty, (await StoredAsync(t.Chat, sent.Seq)).Body);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Editing_to_an_empty_text_is_rejected(string text)
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Text");

        Assert.Equal(HttpStatusCode.BadRequest, (await Edit(t.B, t.Chat, sent.Seq, text)).StatusCode);
    }

    [Fact]
    public async Task Editing_to_a_text_over_the_limit_is_rejected()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Text");

        var response = await Edit(t.B, t.Chat, sent.Seq, new string('a', Message.BodyMaxLength + 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_messages_and_outsiders_get_404()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Text");
        var outsider = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Edit(t.B, t.Chat, 999, "x")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Edit(outsider, t.Chat, sent.Seq, "x")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(t.B, t.Chat, 999)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(outsider, t.Chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task Messages_from_before_a_member_joined_are_not_reachable_for_them()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Alter Verlauf");
        var late = await SignedInAsync();
        // Beitritt nach der Nachricht: Sie liegt zeitlich davor und bleibt verborgen.
        await WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = t.Group, UserId = late.UserId, Role = GroupRole.Moderator, JoinedAt = DateTime.UtcNow.AddMinutes(5) });
            await db.SaveChangesAsync();
            return 0;
        });

        // Auch ein Moderator, der später beitrat, kann sie weder sehen noch löschen.
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(late, t.Chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task Someone_who_left_the_group_can_no_longer_edit_or_delete()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Bevor ich gehe");
        Assert.Equal(HttpStatusCode.NoContent, (await t.B.Client.PostAsync($"/api/groups/{t.Group}/leave", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await Edit(t.B, t.Chat, sent.Seq, "Neu")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(t.B, t.Chat, sent.Seq)).StatusCode);
    }

    // --- Löschen -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_sender_deletes_for_everyone_and_the_text_is_gone()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Geheimer Plan");

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(t.B, t.Chat, sent.Seq)).StatusCode);

        var seen = await FindAsync(t.C, t.Chat, sent.Seq);
        Assert.True(seen.IsDeleted);
        Assert.False(seen.DeletedByModeration);
        Assert.Equal(string.Empty, seen.Body);
        // Der Text ist nicht nur ausgeblendet, sondern aus der Datenbank entfernt.
        var stored = await StoredAsync(t.Chat, sent.Seq);
        Assert.Equal(string.Empty, stored.Body);
        Assert.Equal(t.B.UserId, stored.DeletedById);
        Assert.NotNull(stored.DeletedAt);
    }

    [Fact]
    public async Task Deleting_keeps_the_sequence_gapless_and_later_messages_untouched()
    {
        var t = await GroupAsync();
        var first = await SendAsync(t.B, t.Chat, "Eins");
        var second = await SendAsync(t.C, t.Chat, "Zwei");
        await Delete(t.B, t.Chat, first.Seq);

        var page = (await t.C.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{t.Chat}/messages"))!;

        Assert.Equal([first.Seq, second.Seq], page.Messages.Select(m => m.Seq));
        Assert.Equal("Zwei", page.Messages[1].Body);
        Assert.Equal(second.Seq, page.LastSeq);
    }

    [Fact]
    public async Task Deleting_twice_is_not_an_error_and_changes_nothing()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Text");
        await Delete(t.B, t.Chat, sent.Seq);
        var firstStamp = (await StoredAsync(t.Chat, sent.Seq)).DeletedAt;

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(t.B, t.Chat, sent.Seq)).StatusCode);
        Assert.Equal(firstStamp, (await StoredAsync(t.Chat, sent.Seq)).DeletedAt);
    }

    [Fact]
    public async Task A_member_cannot_delete_other_peoples_messages()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Bleibt");

        var response = await Delete(t.C, t.Chat, sent.Seq);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Bleibt", (await StoredAsync(t.Chat, sent.Seq)).Body);
    }

    [Fact]
    public async Task A_moderator_deletes_a_members_message_and_it_is_marked_as_moderation()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Beleidigung");

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(t.Moderator, t.Chat, sent.Seq)).StatusCode);

        var seenByAuthor = await FindAsync(t.B, t.Chat, sent.Seq);
        Assert.True(seenByAuthor.IsDeleted);
        Assert.True(seenByAuthor.DeletedByModeration);
        Assert.Equal(t.Moderator.UserId, (await StoredAsync(t.Chat, sent.Seq)).DeletedById);
    }

    [Fact]
    public async Task Moderators_cannot_delete_messages_of_admins_or_other_moderators()
    {
        var t = await GroupAsync();
        var fromAdmin = await SendAsync(t.Admin, t.Chat, "Ansage");
        var other = await SignedInAsync();
        await AddMemberAsync(t.Group, other, GroupRole.Moderator);
        var fromPeer = await SendAsync(other, t.Chat, "Von Moderator");

        Assert.Equal(HttpStatusCode.Forbidden, (await Delete(t.Moderator, t.Chat, fromAdmin.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Delete(t.Moderator, t.Chat, fromPeer.Seq)).StatusCode);
        Assert.Equal("Ansage", (await StoredAsync(t.Chat, fromAdmin.Seq)).Body);
    }

    [Fact]
    public async Task Admins_can_delete_messages_of_moderators_and_members()
    {
        var t = await GroupAsync();
        var fromModerator = await SendAsync(t.Moderator, t.Chat, "Von Moderator");
        var fromMember = await SendAsync(t.B, t.Chat, "Von Mitglied");

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(t.Admin, t.Chat, fromModerator.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(t.Admin, t.Chat, fromMember.Seq)).StatusCode);
    }

    [Fact]
    public async Task Moderators_can_remove_old_messages_of_someone_who_has_left()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Hinterlassen");
        await t.B.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(t.Moderator, t.Chat, sent.Seq)).StatusCode);
        Assert.True((await StoredAsync(t.Chat, sent.Seq)).IsDeleted);
    }

    [Fact]
    public async Task A_deleted_message_is_shown_as_deleted_in_the_chat_list()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Letzte Nachricht");
        await Delete(t.B, t.Chat, sent.Seq);

        var list = (await t.C.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!;

        var last = list.Conversations.Single().LastMessage!;
        Assert.True(last.IsDeleted);
        Assert.Equal(string.Empty, last.Body);
    }

    [Fact]
    public async Task The_chat_list_tells_who_may_delete_for_others()
    {
        var t = await GroupAsync();

        async Task<bool> CanAsync(Person p) =>
            (await p.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!.Conversations.Single().CanDeleteForOthers;

        Assert.True(await CanAsync(t.Admin));
        Assert.True(await CanAsync(t.Moderator));
        Assert.False(await CanAsync(t.B));
    }

    // --- Zusammenspiel mit Meldungen ---------------------------------------------------------------------------

    [Fact]
    public async Task A_report_keeps_its_copy_when_the_message_is_edited_or_deleted_afterwards()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Das ist eine Beleidigung");
        var report = await t.C.Client.PostAsJsonAsync(
            $"/api/conversations/{t.Chat}/messages/{sent.Seq}/report", new ReportMemberRequest("Harassment", null));
        Assert.Equal(HttpStatusCode.NoContent, report.StatusCode);

        await Edit(t.B, t.Chat, sent.Seq, "Harmlos");
        await Delete(t.B, t.Chat, sent.Seq);

        var reports = (await t.Admin.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{t.Group}/reports"))!;
        Assert.Equal("Das ist eine Beleidigung", Assert.Single(reports).MessageText);
    }

    [Fact]
    public async Task A_deleted_message_cannot_be_reported()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Wieder weg");
        await Delete(t.B, t.Chat, sent.Seq);

        var response = await t.C.Client.PostAsJsonAsync(
            $"/api/conversations/{t.Chat}/messages/{sent.Seq}/report", new ReportMemberRequest("Harassment", null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task An_edited_message_is_reported_with_its_current_text()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.B, t.Chat, "Erst harmlos");
        await Edit(t.B, t.Chat, sent.Seq, "Dann beleidigend");

        await t.C.Client.PostAsJsonAsync(
            $"/api/conversations/{t.Chat}/messages/{sent.Seq}/report", new ReportMemberRequest("Harassment", null));

        var reports = (await t.Admin.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{t.Group}/reports"))!;
        Assert.Equal("Dann beleidigend", Assert.Single(reports).MessageText);
    }

    // --- Private Unterhaltungen --------------------------------------------------------------------------------

    private async Task<(Guid Chat, Person A, Person B)> DirectAsync()
    {
        var t = await GroupAsync();
        var response = await t.B.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(t.C.UserId));
        Assert.True(response.IsSuccessStatusCode);
        var chat = (await response.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        return (chat, t.B, t.C);
    }

    [Fact]
    public async Task In_a_private_chat_only_the_sender_may_delete_and_nobody_else_not_even_a_group_moderator()
    {
        var (chat, a, b) = await DirectAsync();
        var sent = await SendAsync(a, chat, "Nur für uns");

        Assert.Equal(HttpStatusCode.Forbidden, (await Delete(b, chat, sent.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(a, chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task A_sender_may_delete_even_when_the_private_chat_has_become_read_only()
    {
        var (chat, a, b) = await DirectAsync();
        var sent = await SendAsync(a, chat, "Zurückziehen");
        // Blockade: Die Unterhaltung wird schreibgeschützt.
        await b.Client.PutAsync($"/api/blocks/{a.UserId}", null);

        Assert.Equal(HttpStatusCode.Forbidden, (await Edit(a, chat, sent.Seq, "Neu")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(a, chat, sent.Seq)).StatusCode);
    }
}
