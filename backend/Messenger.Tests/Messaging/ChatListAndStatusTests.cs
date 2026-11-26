using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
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

/// <summary>Chat-Liste, Ungelesen, Lese- und Zustellstatus, Stummschalten über die HTTP-API.</summary>
public sealed class ChatListAndStatusTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync(string? name = null)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        if (name is not null)
        {
            await client.PutAsJsonAsync("/api/profile/me", new Messenger.Application.Profiles.Dtos.UpdateProfileRequest(
                name, null, "de", "Europe/Berlin", true, false, false));
        }

        return new Person(client, auth.User.Id);
    }

    private Task<Guid> AddGroupAsync(string name = "Testgruppe", GroupStatus status = GroupStatus.Active) =>
        WithDbAsync(async db =>
        {
            var group = new Group { Name = name, TargetSize = 8, CreatedAt = Start, LastActivityAt = Start, Status = status };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group.Id;
        });

    private Task AddMemberAsync(Guid group, Person person, GroupMemberStatus status = GroupMemberStatus.Active, int joinedMinutes = 0) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = group, UserId = person.UserId, Role = GroupRole.Member, Status = status, JoinedAt = Start.AddMinutes(joinedMinutes),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    private static async Task<Guid> ChatOfAsync(Person person, Guid group) =>
        (await person.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;

    private static async Task<MessageDto> SendAsync(Person person, Guid conversation, string body)
    {
        var response = await person.Client.PostAsJsonAsync($"/api/conversations/{conversation}/messages",
            new SendMessageRequest(Guid.NewGuid(), body));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!;
    }

    private static async Task<ConversationListDto> ListAsync(Person person) =>
        (await person.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!;

    private static async Task<MessagePageDto> HistoryAsync(Person person, Guid conversation) =>
        (await person.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{conversation}/messages"))!;

    private static Task<HttpResponseMessage> Read(Person person, Guid conversation, long upTo) =>
        person.Client.PostAsJsonAsync($"/api/conversations/{conversation}/read", new MarkSeqRequest(upTo));

    private static Task<HttpResponseMessage> Delivered(Person person, Guid conversation, long upTo) =>
        person.Client.PostAsJsonAsync($"/api/conversations/{conversation}/delivered", new MarkSeqRequest(upTo));

    /// <summary>Den Stand der Nachricht aus Sicht des Absenders (frisch aus dem Verlauf).</summary>
    private static async Task<MessageDto> StateOfAsync(Person sender, Guid conversation, long seq) =>
        (await HistoryAsync(sender, conversation)).Messages.Single(m => m.Seq == seq);

    /// <summary>Gruppe mit drei Mitgliedern (A, B, C) und ihrem Chat.</summary>
    private async Task<(Guid Group, Guid Chat, Person A, Person B, Person C)> TrioAsync()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        var c = await SignedInAsync("Cleo");
        foreach (var p in new[] { a, b, c })
        {
            await AddMemberAsync(group, p);
        }

        return (group, await ChatOfAsync(a, group), a, b, c);
    }

    private async Task<Guid> DirectChatAsync(Person x, Person y)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IConversationProvisioner>()
            .EnsureDirectAsync(x.UserId, y.UserId, CancellationToken.None);
    }

    private Task BlockAsync(Person blocker, Person blocked) =>
        WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = blocker.UserId, BlockedUserId = blocked.UserId, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    // --- Chat-Liste --------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_creates_missing_group_chats_and_shows_every_group_of_the_user()
    {
        var one = await AddGroupAsync("Zeichnen & Musik");
        var two = await AddGroupAsync("Gaming");
        var user = await SignedInAsync();
        await AddMemberAsync(one, user);
        await AddMemberAsync(two, user);
        Assert.Equal(0, await WithDbAsync(db => db.Conversations.CountAsync()));

        var list = await ListAsync(user);

        Assert.Equal(["Gaming", "Zeichnen & Musik"], list.Conversations.Select(c => c.Title).Order());
        Assert.All(list.Conversations, c => Assert.Equal("Group", c.Type));
        Assert.Equal(2, await WithDbAsync(db => db.Conversations.CountAsync()));
        // Ein zweiter Abruf legt nichts neu an.
        await ListAsync(user);
        Assert.Equal(2, await WithDbAsync(db => db.Conversations.CountAsync()));
    }

    [Fact]
    public async Task Groups_the_user_left_or_was_removed_from_are_not_listed()
    {
        var gone = await AddGroupAsync("Weg");
        var removed = await AddGroupAsync("Entfernt");
        var user = await SignedInAsync();
        await AddMemberAsync(gone, user, GroupMemberStatus.Left);
        await AddMemberAsync(removed, user, GroupMemberStatus.Removed);

        Assert.Empty((await ListAsync(user)).Conversations);
    }

    [Fact]
    public async Task The_list_shows_the_last_message_and_sorts_by_latest_activity()
    {
        var older = await AddGroupAsync("Ältere");
        var newer = await AddGroupAsync("Neuere");
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        foreach (var g in new[] { older, newer })
        {
            await AddMemberAsync(g, a);
            await AddMemberAsync(g, b);
        }

        await SendAsync(a, await ChatOfAsync(a, older), "Alt");
        await Task.Delay(30);
        await SendAsync(a, await ChatOfAsync(a, newer), "Neu");

        var list = await ListAsync(b);

        Assert.Equal(["Neuere", "Ältere"], list.Conversations.Select(c => c.Title));
        var last = list.Conversations[0].LastMessage!;
        Assert.Equal("Neu", last.Body);
        Assert.Equal("Anna", last.SenderName);
        Assert.False(last.IsMine);
        Assert.Null(last.Status);
    }

    [Fact]
    public async Task Without_any_message_the_list_still_shows_the_chat_without_a_preview()
    {
        var group = await AddGroupAsync();
        var user = await SignedInAsync();
        await AddMemberAsync(group, user);

        var item = Assert.Single((await ListAsync(user)).Conversations);

        Assert.Null(item.LastMessage);
        Assert.Equal(0, item.UnreadCount);
        Assert.True(item.CanWrite);
    }

    [Fact]
    public async Task Unread_counts_other_peoples_messages_and_drops_to_zero_after_reading()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "Eins");
        await SendAsync(t.A, t.Chat, "Zwei");
        await SendAsync(t.B, t.Chat, "Drei");

        var forC = (await ListAsync(t.C)).Conversations.Single();
        var forA = (await ListAsync(t.A)).Conversations.Single();

        Assert.Equal(3, forC.UnreadCount);
        // Eigene Nachrichten zählen nicht, nur die von Ben.
        Assert.Equal(1, forA.UnreadCount);

        await Read(t.C, t.Chat, 3);

        Assert.Equal(0, (await ListAsync(t.C)).Conversations.Single().UnreadCount);
    }

    [Fact]
    public async Task Reading_up_to_a_middle_message_leaves_the_rest_unread()
    {
        var t = await TrioAsync();
        for (var i = 1; i <= 5; i++)
        {
            await SendAsync(t.A, t.Chat, $"Nachricht {i}");
        }

        await Read(t.B, t.Chat, 2);

        Assert.Equal(3, (await ListAsync(t.B)).Conversations.Single().UnreadCount);
    }

    [Fact]
    public async Task Messages_from_blocked_people_do_not_count_as_unread_but_are_marked_in_the_preview()
    {
        var t = await TrioAsync();
        await BlockAsync(t.C, t.A);
        await SendAsync(t.A, t.Chat, "Von der blockierten Person");

        var item = (await ListAsync(t.C)).Conversations.Single();

        Assert.Equal(0, item.UnreadCount);
        Assert.True(item.LastMessage!.SenderBlockedByMe);
    }

    [Fact]
    public async Task The_total_for_the_badge_excludes_muted_conversations()
    {
        var loud = await AddGroupAsync("Laut");
        var quiet = await AddGroupAsync("Leise");
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        foreach (var g in new[] { loud, quiet })
        {
            await AddMemberAsync(g, a);
            await AddMemberAsync(g, b);
        }

        await SendAsync(a, await ChatOfAsync(a, loud), "x");
        await SendAsync(a, await ChatOfAsync(a, quiet), "y");
        await SendAsync(a, await ChatOfAsync(a, quiet), "z");
        await b.Client.PutAsJsonAsync($"/api/groups/{quiet}/mute", new SetMutedRequest(true));

        var list = await ListAsync(b);

        Assert.Equal(3, list.Conversations.Sum(c => c.UnreadCount));
        Assert.Equal(1, list.TotalUnread);
        Assert.True(list.Conversations.Single(c => c.Title == "Leise").IsMuted);
    }

    [Fact]
    public async Task Messages_from_before_joining_are_neither_counted_nor_shown_as_preview()
    {
        var group = await AddGroupAsync();
        var early = await SignedInAsync();
        var late = await SignedInAsync();
        await AddMemberAsync(group, early, joinedMinutes: 0);
        await AddMemberAsync(group, late, joinedMinutes: 60);
        var chat = await ChatOfAsync(early, group);
        await WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = early.UserId, Seq = 1, ClientMessageId = Guid.NewGuid(), Body = "Alt", CreatedAt = Start.AddMinutes(5) });
            (await db.Conversations.SingleAsync()).LastSeq = 1;
            await db.SaveChangesAsync();
            return 0;
        });

        var item = (await ListAsync(late)).Conversations.Single();

        Assert.Equal(0, item.UnreadCount);
        Assert.Null(item.LastMessage);
    }

    [Fact]
    public async Task A_quiet_group_is_marked_as_quiet()
    {
        var group = await AddGroupAsync(status: GroupStatus.Inactive);
        var user = await SignedInAsync();
        await AddMemberAsync(group, user);

        Assert.True((await ListAsync(user)).Conversations.Single().IsQuiet);
    }

    [Fact]
    public async Task Private_conversations_show_the_other_persons_name_and_whether_writing_is_still_possible()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        var c = await SignedInAsync("Cleo");
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        var withBen = await DirectChatAsync(a, b);
        var withCleo = await DirectChatAsync(a, c);

        var list = await ListAsync(a);

        var ben = list.Conversations.Single(i => i.Id == withBen);
        Assert.Equal("Direct", ben.Type);
        Assert.Equal("Ben", ben.Title);
        Assert.Equal(b.UserId, ben.OtherUserId);
        Assert.True(ben.CanWrite);
        // Mit Cleo teilt Anna keine Gruppe: Der Verlauf bleibt, geschrieben wird nicht mehr.
        Assert.False(list.Conversations.Single(i => i.Id == withCleo).CanWrite);
    }

    [Fact]
    public async Task Private_conversations_of_other_people_are_not_listed()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        await DirectChatAsync(a, b);

        Assert.Empty((await ListAsync(c)).Conversations);
    }

    [Fact]
    public async Task The_list_requires_authentication()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/conversations")).StatusCode);
    }

    // --- Lesen und Zustellen: Zeiger ---------------------------------------------------------------------------

    [Fact]
    public async Task The_read_pointer_only_moves_forward_and_never_beyond_the_last_message()
    {
        var t = await TrioAsync();
        for (var i = 1; i <= 4; i++)
        {
            await SendAsync(t.A, t.Chat, $"{i}");
        }

        await Read(t.B, t.Chat, 3);
        await Read(t.B, t.Chat, 1);
        Assert.Equal(3, (await WithDbAsync(db => db.ConversationMembers.SingleAsync(m => m.UserId == t.B.UserId))).LastReadSeq);

        await Read(t.B, t.Chat, 9999);
        Assert.Equal(4, (await WithDbAsync(db => db.ConversationMembers.SingleAsync(m => m.UserId == t.B.UserId))).LastReadSeq);
    }

    [Fact]
    public async Task Reading_implies_delivery_but_delivery_does_not_imply_reading()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");
        await SendAsync(t.A, t.Chat, "2");

        await Delivered(t.B, t.Chat, 2);
        var afterDelivery = await WithDbAsync(db => db.ConversationMembers.SingleAsync(m => m.UserId == t.B.UserId));
        Assert.Equal(2, afterDelivery.LastDeliveredSeq);
        Assert.Equal(0, afterDelivery.LastReadSeq);

        await Read(t.C, t.Chat, 1);
        var afterRead = await WithDbAsync(db => db.ConversationMembers.SingleAsync(m => m.UserId == t.C.UserId));
        Assert.Equal(1, afterRead.LastReadSeq);
        Assert.Equal(1, afterRead.LastDeliveredSeq);
    }

    [Fact]
    public async Task Marking_twice_is_harmless_and_creates_one_row()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");

        Assert.Equal(HttpStatusCode.NoContent, (await Read(t.B, t.Chat, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Read(t.B, t.Chat, 1)).StatusCode);

        Assert.Equal(1, await WithDbAsync(db => db.ConversationMembers.CountAsync(m => m.UserId == t.B.UserId)));
    }

    [Fact]
    public async Task Parallel_marking_creates_one_row_and_keeps_the_highest_value()
    {
        var t = await TrioAsync();
        for (var i = 1; i <= 6; i++)
        {
            await SendAsync(t.A, t.Chat, $"{i}");
        }

        await Task.WhenAll(Enumerable.Range(1, 6).Select(i => Read(t.B, t.Chat, i)));

        var rows = await WithDbAsync(db => db.ConversationMembers.Where(m => m.UserId == t.B.UserId).ToListAsync());
        var row = Assert.Single(rows);
        Assert.Equal(6, row.LastReadSeq);
    }

    [Fact]
    public async Task Marking_nothing_does_not_create_a_row()
    {
        var t = await TrioAsync();

        await Read(t.B, t.Chat, 0);

        Assert.Equal(0, await WithDbAsync(db => db.ConversationMembers.CountAsync(m => m.UserId == t.B.UserId)));
    }

    [Fact]
    public async Task A_negative_number_is_refused()
    {
        var t = await TrioAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Read(t.B, t.Chat, -1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Delivered(t.B, t.Chat, -1)).StatusCode);
    }

    [Fact]
    public async Task Strangers_and_former_members_cannot_mark_anything_and_get_a_404()
    {
        var t = await TrioAsync();
        var stranger = await SignedInAsync();
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await Read(stranger, t.Chat, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delivered(stranger, t.Chat, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Read(t.C, t.Chat, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Read(t.A, Guid.NewGuid(), 1)).StatusCode);
    }

    [Fact]
    public async Task Marking_requires_authentication()
    {
        var t = await TrioAsync();
        var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync($"/api/conversations/{t.Chat}/read", new MarkSeqRequest(1));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_read_only_private_conversation_can_still_be_marked_as_read()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var chat = await DirectChatAsync(a, b);
        await WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = a.UserId, Seq = 1, ClientMessageId = Guid.NewGuid(), Body = "Hallo", CreatedAt = Start });
            (await db.Conversations.SingleAsync()).LastSeq = 1;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(HttpStatusCode.NoContent, (await Read(b, chat, 1)).StatusCode);
        Assert.Equal(0, (await ListAsync(b)).Conversations.Single().UnreadCount);
    }

    // --- Status für den Absender -------------------------------------------------------------------------------

    [Fact]
    public async Task A_private_message_moves_from_sent_to_delivered_to_read()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        var chat = await DirectChatAsync(a, b);

        var sent = await SendAsync(a, chat, "Hallo Ben");
        Assert.Equal("Sent", sent.Status);
        Assert.Equal(1, sent.RecipientCount);
        Assert.Equal(0, sent.ReadCount);

        await Delivered(b, chat, 1);
        Assert.Equal("Delivered", (await StateOfAsync(a, chat, 1)).Status);

        await Read(b, chat, 1);
        var read = await StateOfAsync(a, chat, 1);
        Assert.Equal("Read", read.Status);
        Assert.Equal(1, read.ReadCount);
    }

    [Fact]
    public async Task Status_is_only_given_for_own_messages()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "Von Anna");

        var seenByB = (await HistoryAsync(t.B, t.Chat)).Messages.Single();

        Assert.Null(seenByB.Status);
        Assert.Null(seenByB.ReadCount);
        Assert.Null(seenByB.RecipientCount);
    }

    [Fact]
    public async Task Fetching_the_history_counts_as_delivery()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");

        await HistoryAsync(t.B, t.Chat);
        await HistoryAsync(t.C, t.Chat);

        Assert.Equal("Delivered", (await StateOfAsync(t.A, t.Chat, 1)).Status);
    }

    [Fact]
    public async Task Fetching_the_chat_list_counts_as_delivery_of_the_latest_message()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");

        await ListAsync(t.B);
        await ListAsync(t.C);

        Assert.Equal("Delivered", (await StateOfAsync(t.A, t.Chat, 1)).Status);
    }

    [Fact]
    public async Task In_a_group_the_status_follows_the_slowest_recipient_and_the_count_shows_the_readers()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");

        await Read(t.B, t.Chat, 1);
        var onlyBRead = await StateOfAsync(t.A, t.Chat, 1);
        Assert.Equal("Sent", onlyBRead.Status);
        Assert.Equal(1, onlyBRead.ReadCount);
        Assert.Equal(2, onlyBRead.RecipientCount);

        await Delivered(t.C, t.Chat, 1);
        Assert.Equal("Delivered", (await StateOfAsync(t.A, t.Chat, 1)).Status);

        await Read(t.C, t.Chat, 1);
        var everyone = await StateOfAsync(t.A, t.Chat, 1);
        Assert.Equal("Read", everyone.Status);
        Assert.Equal(2, everyone.ReadCount);
    }

    [Fact]
    public async Task Someone_who_blocked_the_sender_does_not_count_as_recipient_and_reveals_nothing()
    {
        var t = await TrioAsync();
        await BlockAsync(t.C, t.A);
        await SendAsync(t.A, t.Chat, "1");

        await Read(t.B, t.Chat, 1);
        await Read(t.C, t.Chat, 1);

        var state = await StateOfAsync(t.A, t.Chat, 1);
        Assert.Equal(1, state.RecipientCount);
        Assert.Equal(1, state.ReadCount);
        Assert.Equal("Read", state.Status);
    }

    [Fact]
    public async Task Someone_who_joined_after_the_message_is_not_a_recipient_of_it()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var late = await SignedInAsync();
        await AddMemberAsync(group, a, joinedMinutes: 0);
        await AddMemberAsync(group, b, joinedMinutes: 0);
        await AddMemberAsync(group, late, joinedMinutes: 600);
        var chat = await ChatOfAsync(a, group);
        await WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = a.UserId, Seq = 1, ClientMessageId = Guid.NewGuid(), Body = "Früh", CreatedAt = Start.AddMinutes(10) });
            (await db.Conversations.SingleAsync()).LastSeq = 1;
            await db.SaveChangesAsync();
            return 0;
        });

        await Read(b, chat, 1);

        var state = await StateOfAsync(a, chat, 1);
        Assert.Equal(1, state.RecipientCount);
        Assert.Equal("Read", state.Status);
    }

    [Fact]
    public async Task The_status_is_also_included_in_the_preview_of_the_chat_list()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");
        await Read(t.B, t.Chat, 1);
        await Read(t.C, t.Chat, 1);

        var last = (await ListAsync(t.A)).Conversations.Single().LastMessage!;

        Assert.True(last.IsMine);
        Assert.Equal("Read", last.Status);
    }

    // --- Wer hat gelesen ---------------------------------------------------------------------------------------

    [Fact]
    public async Task The_sender_sees_who_read_who_only_received_and_how_many_are_still_pending()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        var c = await SignedInAsync("Cleo");
        var d = await SignedInAsync("Dora");
        foreach (var p in new[] { a, b, c, d })
        {
            await AddMemberAsync(group, p);
        }

        var chat = await ChatOfAsync(a, group);
        await SendAsync(a, chat, "1");
        await Read(b, chat, 1);
        await Delivered(c, chat, 1);

        var receipts = (await a.Client.GetFromJsonAsync<MessageReceiptsDto>($"/api/conversations/{chat}/messages/1/receipts"))!;

        Assert.Equal(["Ben"], receipts.ReadBy.Select(p => p.DisplayName));
        Assert.Equal(["Cleo"], receipts.DeliveredOnly.Select(p => p.DisplayName));
        Assert.Equal(1, receipts.PendingCount);
    }

    [Fact]
    public async Task Only_the_sender_may_ask_who_read_a_message()
    {
        var t = await TrioAsync();
        await SendAsync(t.A, t.Chat, "1");

        Assert.Equal(HttpStatusCode.NotFound, (await t.B.Client.GetAsync($"/api/conversations/{t.Chat}/messages/1/receipts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await t.A.Client.GetAsync($"/api/conversations/{t.Chat}/messages/99/receipts")).StatusCode);
        var stranger = await SignedInAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/api/conversations/{t.Chat}/messages/1/receipts")).StatusCode);
    }

    [Fact]
    public async Task People_who_blocked_the_sender_do_not_appear_in_the_receipts()
    {
        var t = await TrioAsync();
        await BlockAsync(t.C, t.A);
        await SendAsync(t.A, t.Chat, "1");
        await Read(t.B, t.Chat, 1);
        await Read(t.C, t.Chat, 1);

        var receipts = (await t.A.Client.GetFromJsonAsync<MessageReceiptsDto>($"/api/conversations/{t.Chat}/messages/1/receipts"))!;

        Assert.Equal(["Ben"], receipts.ReadBy.Select(p => p.DisplayName));
        Assert.Empty(receipts.DeliveredOnly);
        Assert.Equal(0, receipts.PendingCount);
    }

    // --- Stummschalten -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Muting_a_group_chat_is_the_same_as_muting_the_group()
    {
        var t = await TrioAsync();

        var response = await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/mute", new SetConversationMutedRequest(true));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True((await ListAsync(t.B)).Conversations.Single().IsMuted);
        Assert.False((await ListAsync(t.A)).Conversations.Single().IsMuted);
        var mine = await t.B.Client.GetFromJsonAsync<List<GroupSummaryDto>>("/api/groups/mine");
        Assert.True(mine!.Single().IsMuted);
    }

    [Fact]
    public async Task Muting_a_private_conversation_only_affects_the_person_who_muted()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        var chat = await DirectChatAsync(a, b);

        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/mute", new SetConversationMutedRequest(true));
        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/mute", new SetConversationMutedRequest(true));

        Assert.True((await ListAsync(a)).Conversations.Single(c => c.Id == chat).IsMuted);
        Assert.False((await ListAsync(b)).Conversations.Single(c => c.Id == chat).IsMuted);

        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/mute", new SetConversationMutedRequest(false));
        Assert.False((await ListAsync(a)).Conversations.Single(c => c.Id == chat).IsMuted);
    }

    [Fact]
    public async Task Strangers_cannot_mute_a_conversation_and_get_a_404()
    {
        var t = await TrioAsync();
        var stranger = await SignedInAsync();

        var response = await stranger.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/mute", new SetConversationMutedRequest(true));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
