using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Nachrichten senden und Verlauf laden über die HTTP-API gegen eine frische Datenbank je Test.</summary>
public sealed class MessageApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<(HttpClient Client, Guid UserId)> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return (client, auth.User.Id);
    }

    private Task<Guid> AddGroupAsync(GroupStatus status = GroupStatus.Active) =>
        WithDbAsync(async db =>
        {
            var group = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start, Status = status };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group.Id;
        });

    private Task AddMemberAsync(Guid group, Guid user, GroupMemberStatus status = GroupMemberStatus.Active, int joinedMinutes = 0) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = group, UserId = user, Role = GroupRole.Member, Status = status, JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Gruppe mit zwei Mitgliedern und ihrem Chat.</summary>
    private async Task<Chat> ChatAsync()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, a.UserId);
        await AddMemberAsync(group, b.UserId);
        var response = await a.Client.GetAsync($"/api/groups/{group}/conversation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        return new Chat(group, id, a, b);
    }

    private sealed record ConversationIdBody(Guid ConversationId);

    private sealed record Chat(Guid Group, Guid Conversation, (HttpClient Client, Guid UserId) A, (HttpClient Client, Guid UserId) B);

    private static Task<HttpResponseMessage> Send(HttpClient client, Guid conversation, string body, Guid? clientId = null) =>
        client.PostAsJsonAsync($"/api/conversations/{conversation}/messages", new SendMessageRequest(clientId ?? Guid.NewGuid(), body));

    private static async Task<MessagePageDto> HistoryAsync(HttpClient client, Guid conversation, string query = "")
    {
        var response = await client.GetAsync($"/api/conversations/{conversation}/messages{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessagePageDto>())!;
    }

    private Task SeedMessagesAsync(Guid conversation, Guid sender, int count, int firstMinute = 0, long firstSeq = 1) =>
        WithDbAsync(async db =>
        {
            for (var i = 0; i < count; i++)
            {
                db.Messages.Add(new Message
                {
                    ConversationId = conversation, SenderId = sender, Seq = firstSeq + i, ClientMessageId = Guid.NewGuid(),
                    Body = $"Nachricht {firstSeq + i}", CreatedAt = Start.AddMinutes(firstMinute + i),
                });
            }

            var chat = await db.Conversations.SingleAsync(c => c.Id == conversation);
            chat.LastSeq = firstSeq + count - 1;
            await db.SaveChangesAsync();
            return 0;
        });

    // --- Gruppenchat finden ------------------------------------------------------------------------------------

    [Fact]
    public async Task Members_get_the_group_chat_and_always_the_same_one()
    {
        var chat = await ChatAsync();

        var again = await chat.B.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{chat.Group}/conversation");

        Assert.Equal(chat.Conversation, again!.ConversationId);
        Assert.Equal(1, await WithDbAsync(db => db.Conversations.CountAsync()));
    }

    [Fact]
    public async Task Strangers_and_unknown_groups_get_the_same_404_when_asking_for_the_chat()
    {
        var chat = await ChatAsync();
        var stranger = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/groups/{chat.Group}/conversation")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/groups/{Guid.NewGuid()}/conversation")).StatusCode);
    }

    // --- Senden ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_member_sends_a_message_and_the_other_sees_it()
    {
        var chat = await ChatAsync();
        var clientId = Guid.NewGuid();

        var response = await Send(chat.A.Client, chat.Conversation, "  Hallo zusammen!  ", clientId);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sent = (await response.Content.ReadFromJsonAsync<MessageDto>())!;
        Assert.Equal(1, sent.Seq);
        Assert.Equal("Hallo zusammen!", sent.Body);
        Assert.True(sent.IsMine);
        Assert.Equal(clientId, sent.ClientMessageId);

        var page = await HistoryAsync(chat.B.Client, chat.Conversation);
        var seen = Assert.Single(page.Messages);
        Assert.Equal("Hallo zusammen!", seen.Body);
        Assert.False(seen.IsMine);
        Assert.Null(seen.ClientMessageId);
        Assert.Equal(chat.A.UserId, seen.SenderId);
        Assert.Equal("Testperson", seen.SenderName);
    }

    [Fact]
    public async Task Numbers_count_up_without_gaps_and_the_page_reports_the_last_one()
    {
        var chat = await ChatAsync();

        for (var i = 1; i <= 5; i++)
        {
            var sender = i % 2 == 0 ? chat.A.Client : chat.B.Client;
            var sent = (await (await Send(sender, chat.Conversation, $"Nachricht {i}")).Content.ReadFromJsonAsync<MessageDto>())!;
            Assert.Equal(i, sent.Seq);
        }

        var page = await HistoryAsync(chat.A.Client, chat.Conversation);
        Assert.Equal([1L, 2, 3, 4, 5], page.Messages.Select(m => m.Seq));
        Assert.Equal(5, page.LastSeq);
        Assert.False(page.HasMore);
    }

    [Fact]
    public async Task Repeating_a_send_with_the_same_client_id_returns_the_stored_message_and_creates_no_second()
    {
        var chat = await ChatAsync();
        var clientId = Guid.NewGuid();
        var first = await Send(chat.A.Client, chat.Conversation, "Original", clientId);

        // Nach einem Verbindungsabbruch sendet der Client dieselbe ID noch einmal, hier sogar mit anderem Text.
        var second = await Send(chat.A.Client, chat.Conversation, "Anderer Text", clientId);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var a = (await first.Content.ReadFromJsonAsync<MessageDto>())!;
        var b = (await second.Content.ReadFromJsonAsync<MessageDto>())!;
        Assert.Equal(a.Id, b.Id);
        Assert.Equal("Original", b.Body);
        Assert.Equal(1, await WithDbAsync(db => db.Messages.CountAsync()));
        Assert.Equal(1, (await WithDbAsync(db => db.Conversations.SingleAsync())).LastSeq);
    }

    [Fact]
    public async Task Parallel_repeats_of_the_same_client_id_create_exactly_one_message()
    {
        var chat = await ChatAsync();
        var clientId = Guid.NewGuid();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Send(chat.A.Client, chat.Conversation, "Einmal", clientId)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, await WithDbAsync(db => db.Messages.CountAsync()));
    }

    [Fact]
    public async Task A_client_id_cannot_be_reused_for_a_different_conversation()
    {
        var chat = await ChatAsync();
        var other = await AddGroupAsync();
        await AddMemberAsync(other, chat.A.UserId);
        var otherChat = (await chat.A.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{other}/conversation"))!.ConversationId;
        var clientId = Guid.NewGuid();
        await Send(chat.A.Client, chat.Conversation, "Eins", clientId);

        var response = await Send(chat.A.Client, otherChat, "Zwei", clientId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await WithDbAsync(db => db.Messages.CountAsync()));
    }

    [Fact]
    public async Task Different_senders_may_use_the_same_client_id()
    {
        var chat = await ChatAsync();
        var clientId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Created, (await Send(chat.A.Client, chat.Conversation, "A", clientId)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Send(chat.B.Client, chat.Conversation, "B", clientId)).StatusCode);
    }

    [Fact]
    public async Task Many_simultaneous_senders_get_unique_gapless_numbers()
    {
        var chat = await ChatAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            Send(i % 2 == 0 ? chat.A.Client : chat.B.Client, chat.Conversation, $"Gleichzeitig {i}")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var seqs = await WithDbAsync(db => db.Messages.OrderBy(m => m.Seq).Select(m => m.Seq).ToListAsync());
        Assert.Equal(Enumerable.Range(1, 20).Select(i => (long)i), seqs);
        Assert.Equal(20, (await WithDbAsync(db => db.Conversations.SingleAsync())).LastSeq);
    }

    [Fact]
    public async Task Text_is_stored_as_text_with_line_breaks_and_without_any_html_handling()
    {
        var chat = await ChatAsync();

        var sent = (await (await Send(chat.A.Client, chat.Conversation, "Zeile eins\nZeile zwei <b>fett</b> & mehr")).Content.ReadFromJsonAsync<MessageDto>())!;

        Assert.Equal("Zeile eins\nZeile zwei <b>fett</b> & mehr", sent.Body);
    }

    // --- Validierung -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t ")]
    public async Task Empty_messages_are_refused(string body)
    {
        var chat = await ChatAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(chat.A.Client, chat.Conversation, body)).StatusCode);
        Assert.Equal(0, await WithDbAsync(db => db.Messages.CountAsync()));
    }

    [Fact]
    public async Task The_message_length_is_limited_to_the_maximum()
    {
        var chat = await ChatAsync();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send(chat.A.Client, chat.Conversation, new string('a', Message.BodyMaxLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await Send(chat.A.Client, chat.Conversation, new string('a', Message.BodyMaxLength))).StatusCode);
    }

    [Fact]
    public async Task Surrounding_whitespace_does_not_count_towards_the_limit()
    {
        var chat = await ChatAsync();

        var response = await Send(chat.A.Client, chat.Conversation, "   " + new string('a', Message.BodyMaxLength) + "   ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_missing_body_or_an_empty_client_id_is_refused()
    {
        var chat = await ChatAsync();

        var noBody = await chat.A.Client.PostAsJsonAsync($"/api/conversations/{chat.Conversation}/messages",
            new { clientMessageId = Guid.NewGuid() });
        var noId = await Send(chat.A.Client, chat.Conversation, "Hallo", Guid.Empty);

        Assert.Equal(HttpStatusCode.BadRequest, noBody.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noId.StatusCode);
    }

    // --- Rechte ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Strangers_can_neither_read_nor_write_and_cannot_tell_the_chat_exists()
    {
        var chat = await ChatAsync();
        var stranger = await SignedInAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Send(stranger.Client, chat.Conversation, "Hallo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/conversations/{chat.Conversation}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(stranger.Client, Guid.NewGuid(), "Hallo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/conversations/{Guid.NewGuid()}/messages")).StatusCode);
        Assert.Equal(0, await WithDbAsync(db => db.Messages.CountAsync()));
    }

    [Theory]
    [InlineData(GroupMemberStatus.Left)]
    [InlineData(GroupMemberStatus.Removed)]
    public async Task People_who_left_or_were_removed_lose_access_at_once(GroupMemberStatus status)
    {
        var chat = await ChatAsync();
        await Send(chat.A.Client, chat.Conversation, "Vorher");
        await WithDbAsync(async db =>
        {
            (await db.GroupMembers.SingleAsync(m => m.UserId == chat.B.UserId)).Status = status;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(HttpStatusCode.NotFound, (await Send(chat.B.Client, chat.Conversation, "Nachher")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await chat.B.Client.GetAsync($"/api/conversations/{chat.Conversation}/messages")).StatusCode);
    }

    [Fact]
    public async Task Leaving_through_the_api_cuts_off_the_chat_immediately()
    {
        var chat = await ChatAsync();
        await Send(chat.B.Client, chat.Conversation, "Hallo");

        await chat.B.Client.PostAsync($"/api/groups/{chat.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await chat.B.Client.GetAsync($"/api/conversations/{chat.Conversation}/messages")).StatusCode);
        Assert.Single((await HistoryAsync(chat.A.Client, chat.Conversation)).Messages);
    }

    [Fact]
    public async Task The_endpoints_require_authentication()
    {
        var chat = await ChatAsync();
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/conversations/{chat.Conversation}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(anonymous, chat.Conversation, "Hallo")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/groups/{chat.Group}/conversation")).StatusCode);
    }

    [Fact]
    public async Task A_read_only_private_conversation_is_readable_but_refuses_new_messages_neutrally()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var chat = await scope.ServiceProvider.GetRequiredService<IConversationProvisioner>()
            .EnsureDirectAsync(a.UserId, b.UserId, CancellationToken.None);
        await SeedMessagesAsync(chat, a.UserId, 2);

        // Die beiden teilen keine Gruppe: lesen geht, schreiben nicht.
        var read = await HistoryAsync(b.Client, chat);
        var write = await Send(b.Client, chat, "Hallo");

        Assert.Equal(2, read.Messages.Count);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.Equal(2, await WithDbAsync(db => db.Messages.CountAsync()));
    }

    // --- Verlauf -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_default_page_has_the_newest_messages_in_ascending_order_and_older_ones_can_be_paged()
    {
        var chat = await ChatAsync();
        await SeedMessagesAsync(chat.Conversation, chat.A.UserId, 120);

        var newest = await HistoryAsync(chat.B.Client, chat.Conversation);
        Assert.Equal(50, newest.Messages.Count);
        Assert.Equal(71, newest.Messages[0].Seq);
        Assert.Equal(120, newest.Messages[^1].Seq);
        Assert.True(newest.HasMore);
        Assert.Equal(120, newest.LastSeq);

        var older = await HistoryAsync(chat.B.Client, chat.Conversation, $"?before={newest.Messages[0].Seq}");
        Assert.Equal(50, older.Messages.Count);
        Assert.Equal(21, older.Messages[0].Seq);
        Assert.Equal(70, older.Messages[^1].Seq);
        Assert.True(older.HasMore);

        var oldest = await HistoryAsync(chat.B.Client, chat.Conversation, $"?before={older.Messages[0].Seq}");
        Assert.Equal(20, oldest.Messages.Count);
        Assert.Equal(1, oldest.Messages[0].Seq);
        Assert.False(oldest.HasMore);
    }

    [Fact]
    public async Task Catching_up_with_after_seq_returns_everything_newer_in_ascending_order()
    {
        var chat = await ChatAsync();
        await SeedMessagesAsync(chat.Conversation, chat.A.UserId, 30);

        var page = await HistoryAsync(chat.B.Client, chat.Conversation, "?afterSeq=25");
        Assert.Equal([26L, 27, 28, 29, 30], page.Messages.Select(m => m.Seq));
        Assert.False(page.HasMore);

        var partial = await HistoryAsync(chat.B.Client, chat.Conversation, "?afterSeq=10&limit=5");
        Assert.Equal([11L, 12, 13, 14, 15], partial.Messages.Select(m => m.Seq));
        Assert.True(partial.HasMore);

        var none = await HistoryAsync(chat.B.Client, chat.Conversation, "?afterSeq=30");
        Assert.Empty(none.Messages);
        Assert.False(none.HasMore);
    }

    [Fact]
    public async Task The_page_size_is_limited_and_a_nonsensical_limit_falls_back_to_the_default()
    {
        var chat = await ChatAsync();
        await SeedMessagesAsync(chat.Conversation, chat.A.UserId, 130);

        Assert.Equal(100, (await HistoryAsync(chat.A.Client, chat.Conversation, "?limit=1000")).Messages.Count);
        Assert.Equal(3, (await HistoryAsync(chat.A.Client, chat.Conversation, "?limit=3")).Messages.Count);
        Assert.Equal(50, (await HistoryAsync(chat.A.Client, chat.Conversation, "?limit=-5")).Messages.Count);
    }

    [Fact]
    public async Task Before_and_after_seq_cannot_be_combined()
    {
        var chat = await ChatAsync();

        var response = await chat.A.Client.GetAsync($"/api/conversations/{chat.Conversation}/messages?before=5&afterSeq=2");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_empty_chat_returns_an_empty_page()
    {
        var chat = await ChatAsync();

        var page = await HistoryAsync(chat.A.Client, chat.Conversation);

        Assert.Empty(page.Messages);
        Assert.False(page.HasMore);
        Assert.Equal(0, page.LastSeq);
    }

    [Fact]
    public async Task Someone_who_joined_later_only_sees_messages_from_their_joining_date()
    {
        var group = await AddGroupAsync();
        var early = await SignedInAsync();
        var late = await SignedInAsync();
        await AddMemberAsync(group, early.UserId, joinedMinutes: 0);
        await AddMemberAsync(group, late.UserId, joinedMinutes: 10);
        var conversation = (await early.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        // Nachrichten 1 bis 10 vor dem Beitritt (Minuten 0 bis 9), 11 bis 15 danach.
        await SeedMessagesAsync(conversation, early.UserId, 15);

        var seenByLate = await HistoryAsync(late.Client, conversation);
        var seenByEarly = await HistoryAsync(early.Client, conversation);

        Assert.Equal(Enumerable.Range(11, 5).Select(i => (long)i), seenByLate.Messages.Select(m => m.Seq));
        Assert.Equal(15, seenByEarly.Messages.Count);
        // Auch beim Blättern und Nachladen bleibt der frühere Verlauf verborgen.
        Assert.Empty((await HistoryAsync(late.Client, conversation, "?before=11")).Messages);
        Assert.Equal(5, (await HistoryAsync(late.Client, conversation, "?afterSeq=0")).Messages.Count);
    }

    [Fact]
    public async Task Messages_of_blocked_people_are_flagged_for_the_blocker_only_and_keep_their_text()
    {
        var chat = await ChatAsync();
        await Send(chat.A.Client, chat.Conversation, "Von A");
        await Send(chat.B.Client, chat.Conversation, "Von B");
        await WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = chat.A.UserId, BlockedUserId = chat.B.UserId, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

        var seenByBlocker = await HistoryAsync(chat.A.Client, chat.Conversation);
        var seenByBlocked = await HistoryAsync(chat.B.Client, chat.Conversation);

        var fromB = seenByBlocker.Messages.Single(m => m.SenderId == chat.B.UserId);
        Assert.True(fromB.SenderBlockedByMe);
        Assert.Equal("Von B", fromB.Body);
        Assert.False(seenByBlocker.Messages.Single(m => m.SenderId == chat.A.UserId).SenderBlockedByMe);
        Assert.All(seenByBlocked.Messages, m => Assert.False(m.SenderBlockedByMe));
    }

    // --- Gruppenaktivität --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_message_updates_the_activity_of_the_group()
    {
        var chat = await ChatAsync();

        await Send(chat.A.Client, chat.Conversation, "Hallo");

        var group = await WithDbAsync(db => db.Groups.SingleAsync(g => g.Id == chat.Group));
        Assert.True(group.LastActivityAt > Start);
        var conversation = await WithDbAsync(db => db.Conversations.SingleAsync());
        Assert.NotNull(conversation.LastMessageAt);
    }

    [Fact]
    public async Task A_message_wakes_up_a_quiet_group()
    {
        var group = await AddGroupAsync(GroupStatus.Inactive);
        var user = await SignedInAsync();
        await AddMemberAsync(group, user.UserId);
        var conversation = (await user.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;

        await Send(user.Client, conversation, "Wir sind zurück");

        Assert.Equal(GroupStatus.Active, (await WithDbAsync(db => db.Groups.SingleAsync())).Status);
    }

    // --- Begrenzung --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sending_is_limited_per_user_and_does_not_affect_others()
    {
        var chat = await ChatAsync();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 32; i++)
        {
            statuses.Add((await Send(chat.A.Client, chat.Conversation, $"Spam {i}")).StatusCode);
        }

        Assert.Equal(30, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
        Assert.Equal(HttpStatusCode.Created, (await Send(chat.B.Client, chat.Conversation, "Ich darf noch")).StatusCode);
    }
}
