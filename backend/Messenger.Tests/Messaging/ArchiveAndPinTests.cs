using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Archivieren und Anheften (ADR-007, Schritt 4): persönlich, begrenzt, und mit Rückkehr bei neuen Nachrichten.</summary>
public sealed class ArchiveAndPinTests : IDisposable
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

    private async Task<Person> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return new Person(client, auth.User.Id);
    }

    /// <summary>Eine Gruppe mit diesen Personen als Mitgliedern. Gibt Gruppe und Chat zurück.</summary>
    private async Task<(Guid Group, Guid Chat)> GroupWithAsync(params Person[] members)
    {
        var group = await WithDbAsync(async db =>
        {
            var g = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(g);
            await db.SaveChangesAsync();
            foreach (var m in members)
                db.GroupMembers.Add(new GroupMember { GroupId = g.Id, UserId = m.UserId, Role = GroupRole.Member, JoinedAt = Start });
            await db.SaveChangesAsync();
            return g.Id;
        });
        var chat = (await members[0].Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        return (group, chat);
    }

    private static Task<HttpResponseMessage> Archive(Person who, Guid chat, bool archived = true) =>
        who.Client.PutAsJsonAsync($"/api/conversations/{chat}/archive", new SetConversationArchivedRequest(archived));

    private static Task<HttpResponseMessage> Pin(Person who, Guid chat, bool pinned = true) =>
        who.Client.PutAsJsonAsync($"/api/conversations/{chat}/pin", new SetConversationPinnedRequest(pinned));

    private static async Task<ConversationListDto> ListAsync(Person who) =>
        (await who.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!;

    private static async Task<ConversationSummaryDto> SummaryAsync(Person who, Guid chat) =>
        (await ListAsync(who)).Conversations.Single(c => c.Id == chat);

    private static async Task SendAsync(Person who, Guid chat, string text)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>Legt weitere Gruppen mit derselben Person an, damit sie mehrere Chats hat.</summary>
    private async Task<List<Guid>> ManyChatsAsync(Person me, int count)
    {
        var chats = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            var other = await SignedInAsync();
            chats.Add((await GroupWithAsync(me, other)).Chat);
        }

        return chats;
    }

    // --- Archivieren -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Archiving_changes_only_my_view_and_the_others_keep_the_chat_in_their_list()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);

        Assert.Equal(HttpStatusCode.NoContent, (await Archive(a, chat)).StatusCode);

        Assert.True((await SummaryAsync(a, chat)).IsArchived);
        Assert.False((await SummaryAsync(b, chat)).IsArchived);
    }

    [Fact]
    public async Task Archiving_works_in_private_chats_and_read_only_chats_too()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await GroupWithAsync(a, b);
        var direct = await a.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(b.UserId));
        var chat = (await direct.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        await SendAsync(a, chat, "Hallo");
        // Blockade: schreibgeschützt, aber wegräumen darf man ihn trotzdem.
        await b.Client.PutAsync($"/api/blocks/{a.UserId}", null);

        Assert.Equal(HttpStatusCode.NoContent, (await Archive(b, chat)).StatusCode);
        Assert.True((await SummaryAsync(b, chat)).IsArchived);
    }

    [Fact]
    public async Task Archiving_and_unarchiving_twice_is_not_an_error()
    {
        var a = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, await SignedInAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await Archive(a, chat)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Archive(a, chat)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Archive(a, chat, archived: false)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Archive(a, chat, archived: false)).StatusCode);
        Assert.False((await SummaryAsync(a, chat)).IsArchived);
    }

    [Fact]
    public async Task Archived_chats_do_not_count_for_the_badge()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        // A stummt nicht, sondern archiviert, danach schreibt B. Die Nachricht holt den Chat zurück (siehe unten),
        // darum wird hier erst archiviert, nachdem eine Nachricht da ist.
        await SendAsync(b, chat, "Hallo");
        Assert.Equal(1, (await ListAsync(a)).TotalUnread);

        await Archive(a, chat);

        Assert.Equal(0, (await ListAsync(a)).TotalUnread);
        Assert.Equal(1, (await SummaryAsync(a, chat)).UnreadCount);
    }

    [Fact]
    public async Task Archiving_removes_a_pin()
    {
        var a = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, await SignedInAsync());
        await Pin(a, chat);

        await Archive(a, chat);

        var summary = await SummaryAsync(a, chat);
        Assert.True(summary.IsArchived);
        Assert.Null(summary.PinnedAt);
    }

    [Fact]
    public async Task Outsiders_and_unknown_chats_get_404_and_nothing_changes()
    {
        var a = await SignedInAsync();
        var outsider = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, await SignedInAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await Archive(outsider, chat)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Pin(outsider, chat)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Archive(a, Guid.NewGuid())).StatusCode);
        Assert.Equal(0, await WithDbAsync(db => db.ConversationMembers.CountAsync(m => m.UserId == outsider.UserId)));
    }

    [Fact]
    public async Task Former_members_cannot_archive_or_pin()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (group, chat) = await GroupWithAsync(a, b);
        await b.Client.PostAsync($"/api/groups/{group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await Archive(b, chat)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Pin(b, chat)).StatusCode);
    }

    [Fact]
    public async Task Archive_and_pin_require_authentication()
    {
        var anonymous = _factory.CreateClient();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/api/conversations/{id}/archive", new SetConversationArchivedRequest(true))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/api/conversations/{id}/pin", new SetConversationPinnedRequest(true))).StatusCode);
    }

    // --- Anheften ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pinning_marks_my_chat_only_and_unpinning_clears_it()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);

        Assert.Equal(HttpStatusCode.NoContent, (await Pin(a, chat)).StatusCode);

        Assert.NotNull((await SummaryAsync(a, chat)).PinnedAt);
        Assert.Null((await SummaryAsync(b, chat)).PinnedAt);
        await Pin(a, chat, pinned: false);
        Assert.Null((await SummaryAsync(a, chat)).PinnedAt);
    }

    [Fact]
    public async Task Pinning_twice_keeps_the_first_time_and_unpinning_something_unpinned_is_fine()
    {
        var a = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, await SignedInAsync());
        await Pin(a, chat);
        var first = (await SummaryAsync(a, chat)).PinnedAt;
        await Task.Delay(30);

        await Pin(a, chat);

        Assert.Equal(first, (await SummaryAsync(a, chat)).PinnedAt);
        var other = (await GroupWithAsync(a, await SignedInAsync())).Chat;
        Assert.Equal(HttpStatusCode.NoContent, (await Pin(a, other, pinned: false)).StatusCode);
    }

    [Fact]
    public async Task At_most_three_chats_can_be_pinned_and_the_fourth_is_refused_with_a_clear_message()
    {
        var a = await SignedInAsync();
        var chats = await ManyChatsAsync(a, 4);
        foreach (var chat in chats.Take(3)) Assert.Equal(HttpStatusCode.NoContent, (await Pin(a, chat)).StatusCode);

        var fourth = await Pin(a, chats[3]);

        Assert.Equal(HttpStatusCode.Conflict, fourth.StatusCode);
        Assert.Contains("höchstens 3", await fourth.Content.ReadAsStringAsync());
        Assert.Null((await SummaryAsync(a, chats[3])).PinnedAt);
    }

    [Fact]
    public async Task Making_room_by_unpinning_lets_another_chat_in()
    {
        var a = await SignedInAsync();
        var chats = await ManyChatsAsync(a, 4);
        foreach (var chat in chats.Take(3)) await Pin(a, chat);

        await Pin(a, chats[0], pinned: false);

        Assert.Equal(HttpStatusCode.NoContent, (await Pin(a, chats[3])).StatusCode);
    }

    [Fact]
    public async Task Pins_of_chats_that_are_gone_do_not_use_up_places()
    {
        var a = await SignedInAsync();
        var gone = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var other = await SignedInAsync();
            var (group, chat) = await GroupWithAsync(a, other);
            await Pin(a, chat);
            await a.Client.PostAsync($"/api/groups/{group}/leave", null);
            gone.Add(chat);
        }

        var (_, fresh) = await GroupWithAsync(a, await SignedInAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await Pin(a, fresh)).StatusCode);
    }

    [Fact]
    public async Task The_limit_is_per_person()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var shared = new List<Guid>();
        for (var i = 0; i < 4; i++) shared.Add((await GroupWithAsync(a, b)).Chat);
        foreach (var chat in shared.Take(3)) await Pin(a, chat);

        Assert.Equal(HttpStatusCode.NoContent, (await Pin(b, shared[3])).StatusCode);
    }

    [Fact]
    public async Task Pinning_an_archived_chat_brings_it_back_to_the_list()
    {
        var a = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, await SignedInAsync());
        await Archive(a, chat);

        await Pin(a, chat);

        var summary = await SummaryAsync(a, chat);
        Assert.False(summary.IsArchived);
        Assert.NotNull(summary.PinnedAt);
    }

    [Fact]
    public async Task Pinned_chats_report_when_they_were_pinned_so_the_older_pin_comes_first()
    {
        var a = await SignedInAsync();
        var chats = await ManyChatsAsync(a, 2);
        await Pin(a, chats[1]);
        await Task.Delay(30);
        await Pin(a, chats[0]);

        var list = (await ListAsync(a)).Conversations;

        Assert.True(list.Single(c => c.Id == chats[1]).PinnedAt < list.Single(c => c.Id == chats[0]).PinnedAt);
    }

    // --- Rückkehr bei neuen Nachrichten ------------------------------------------------------------------------

    [Fact]
    public async Task A_new_message_brings_an_archived_chat_back()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await Archive(a, chat);

        await SendAsync(b, chat, "Bist du da?");

        Assert.False((await SummaryAsync(a, chat)).IsArchived);
    }

    [Fact]
    public async Task A_muted_chat_stays_in_the_archive()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/mute", new SetConversationMutedRequest(true));
        await Archive(a, chat);

        await SendAsync(b, chat, "Bist du da?");

        var summary = await SummaryAsync(a, chat);
        Assert.True(summary.IsArchived);
        Assert.Equal(1, summary.UnreadCount);
    }

    [Fact]
    public async Task A_muted_private_chat_stays_in_the_archive_too()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await GroupWithAsync(a, b);
        var chat = (await (await a.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(b.UserId)))
            .Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        await SendAsync(a, chat, "Hallo");
        await b.Client.PutAsJsonAsync($"/api/conversations/{chat}/mute", new SetConversationMutedRequest(true));
        await Archive(b, chat);

        await SendAsync(a, chat, "Noch da?");

        Assert.True((await SummaryAsync(b, chat)).IsArchived);
    }

    [Fact]
    public async Task Writing_in_an_archived_chat_brings_it_back_for_the_writer()
    {
        var a = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, await SignedInAsync());
        await Archive(a, chat);

        await SendAsync(a, chat, "Mir fällt noch etwas ein");

        Assert.False((await SummaryAsync(a, chat)).IsArchived);
    }

    [Fact]
    public async Task A_message_from_someone_I_blocked_does_not_bring_the_chat_back()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b, c);
        await Archive(a, chat);
        await a.Client.PutAsync($"/api/blocks/{b.UserId}", null);

        await SendAsync(b, chat, "Hallo?");
        Assert.True((await SummaryAsync(a, chat)).IsArchived);

        await SendAsync(c, chat, "Hallo von jemand anderem");
        Assert.False((await SummaryAsync(a, chat)).IsArchived);
    }

    [Fact]
    public async Task A_file_message_brings_the_chat_back_too()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await Archive(a, chat);
        var form = new MultipartFormDataContent
        {
            { new StringContent(Guid.NewGuid().ToString()), "clientMessageId" },
            { new ByteArrayContent(Samples.Pdf()), "file", "Plan.pdf" },
        };

        var response = await b.Client.PostAsync($"/api/conversations/{chat}/attachments", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False((await SummaryAsync(a, chat)).IsArchived);
    }

    [Fact]
    public async Task Only_those_who_archived_are_touched_and_others_stay_as_they_are()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b, c);
        await Archive(a, chat);
        await Archive(b, chat);
        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/mute", new SetConversationMutedRequest(true));

        await SendAsync(c, chat, "Hallo ihr");

        Assert.True((await SummaryAsync(a, chat)).IsArchived);
        Assert.False((await SummaryAsync(b, chat)).IsArchived);
        Assert.False((await SummaryAsync(c, chat)).IsArchived);
    }

    [Fact]
    public async Task Unread_counts_and_read_pointers_are_not_touched_by_archiving()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await SendAsync(b, chat, "Eins");
        await SendAsync(b, chat, "Zwei");
        var before = await SummaryAsync(a, chat);

        await Archive(a, chat);
        await Archive(a, chat, archived: false);

        var after = await SummaryAsync(a, chat);
        Assert.Equal((before.UnreadCount, before.LastReadSeq), (after.UnreadCount, after.LastReadSeq));
    }
}
