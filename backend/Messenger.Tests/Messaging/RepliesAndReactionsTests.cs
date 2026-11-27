using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Antworten mit Zitat und Reaktionen (ADR-007, Schritt 2).</summary>
public sealed class RepliesAndReactionsTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private sealed record Setup(Guid Group, Guid Chat, Person A, Person B, Person C);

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

    private Task<Guid> NewGroupAsync() =>
        WithDbAsync(async db =>
        {
            var g = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(g);
            await db.SaveChangesAsync();
            return g.Id;
        });

    private Task AddMemberAsync(Guid group, Person person, DateTime? joinedAt = null) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = group, UserId = person.UserId, Role = GroupRole.Member, JoinedAt = joinedAt ?? Start });
            await db.SaveChangesAsync();
            return 0;
        });

    private async Task<Guid> ChatOfAsync(Person who, Guid group) =>
        (await who.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;

    private async Task<Setup> GroupAsync()
    {
        var group = await NewGroupAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        await AddMemberAsync(group, c);
        return new Setup(group, await ChatOfAsync(a, group), a, b, c);
    }

    private static async Task<MessageDto> SendAsync(Person who, Guid chat, string text, Guid? replyTo = null)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text, replyTo));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!;
    }

    private static Task<HttpResponseMessage> TrySend(Person who, Guid chat, string text, Guid? replyTo) =>
        who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text, replyTo));

    private static Task<HttpResponseMessage> React(Person who, Guid chat, long seq, string emoji, bool active = true) =>
        who.Client.PutAsJsonAsync($"/api/conversations/{chat}/messages/{seq}/reaction", new SetReactionRequest(emoji, active));

    private static async Task<List<ReactionDto>> ReactOkAsync(Person who, Guid chat, long seq, string emoji, bool active = true)
    {
        var response = await React(who, chat, seq, emoji, active);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<ReactionDto>>())!;
    }

    private static async Task<MessageDto> FindAsync(Person viewer, Guid chat, long seq) =>
        (await viewer.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{chat}/messages"))!.Messages.Single(m => m.Seq == seq);

    private static Task<HttpResponseMessage> Delete(Person who, Guid chat, long seq) =>
        who.Client.DeleteAsync($"/api/conversations/{chat}/messages/{seq}");

    private const string Up = "👍";
    private const string Heart = "❤️";
    private const string Party = "🎉";

    // --- Antworten ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_reply_carries_a_quote_of_the_original_for_everyone()
    {
        var t = await GroupAsync();
        var question = await SendAsync(t.A, t.Chat, "Wann treffen wir uns?");

        var answer = await SendAsync(t.B, t.Chat, "Um 18 Uhr", question.Id);

        Assert.NotNull(answer.ReplyTo);
        foreach (var viewer in new[] { t.A, t.B, t.C })
        {
            var seen = (await FindAsync(viewer, t.Chat, answer.Seq)).ReplyTo!;
            Assert.Equal(question.Id, seen.MessageId);
            Assert.Equal(question.Seq, seen.Seq);
            Assert.Equal(t.A.UserId, seen.SenderId);
            Assert.Equal("Wann treffen wir uns?", seen.Text);
            Assert.False(seen.IsDeleted);
            Assert.False(seen.Unavailable);
        }
    }

    [Fact]
    public async Task A_message_without_a_reply_has_no_quote()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Einfach so");

        Assert.Null((await FindAsync(t.B, t.Chat, sent.Seq)).ReplyTo);
    }

    [Fact]
    public async Task The_quote_is_shortened_and_flattened()
    {
        var t = await GroupAsync();
        var original = await SendAsync(t.A, t.Chat, "Zeile eins\n\n   Zeile   zwei " + new string('x', 200));

        var answer = await SendAsync(t.B, t.Chat, "Ok", original.Id);

        var quote = answer.ReplyTo!.Text;
        Assert.StartsWith("Zeile eins Zeile zwei x", quote);
        Assert.Equal(140, quote.Length);
        Assert.EndsWith("…", quote);
    }

    [Fact]
    public async Task Replying_to_an_unknown_message_or_one_from_another_chat_is_404()
    {
        var t = await GroupAsync();
        var otherGroup = await NewGroupAsync();
        await AddMemberAsync(otherGroup, t.A);
        var otherChat = await ChatOfAsync(t.A, otherGroup);
        var foreign = await SendAsync(t.A, otherChat, "Anderer Chat");

        Assert.Equal(HttpStatusCode.NotFound, (await TrySend(t.A, t.Chat, "Hallo", Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TrySend(t.A, t.Chat, "Hallo", foreign.Id)).StatusCode);
    }

    [Fact]
    public async Task Replying_to_a_deleted_message_is_refused()
    {
        var t = await GroupAsync();
        var original = await SendAsync(t.A, t.Chat, "Weg");
        await Delete(t.A, t.Chat, original.Seq);

        Assert.Equal(HttpStatusCode.Conflict, (await TrySend(t.B, t.Chat, "Antwort", original.Id)).StatusCode);
    }

    [Fact]
    public async Task When_the_original_is_deleted_later_the_quote_shows_only_the_placeholder_state()
    {
        var t = await GroupAsync();
        var original = await SendAsync(t.A, t.Chat, "Geheimer Plan");
        var answer = await SendAsync(t.B, t.Chat, "Klingt gut", original.Id);
        await Delete(t.A, t.Chat, original.Seq);

        var quote = (await FindAsync(t.C, t.Chat, answer.Seq)).ReplyTo!;

        Assert.True(quote.IsDeleted);
        Assert.Equal(string.Empty, quote.Text);
        Assert.False(quote.Unavailable);
    }

    [Fact]
    public async Task The_quote_does_not_show_text_of_a_person_the_viewer_blocked()
    {
        var t = await GroupAsync();
        var original = await SendAsync(t.A, t.Chat, "Von jemandem, den C blockiert");
        var answer = await SendAsync(t.B, t.Chat, "Antwort", original.Id);
        await t.C.Client.PutAsync($"/api/blocks/{t.A.UserId}", null);

        var quote = (await FindAsync(t.C, t.Chat, answer.Seq)).ReplyTo!;

        Assert.True(quote.SenderBlockedByMe);
        Assert.Equal(string.Empty, quote.Text);
        // Alle anderen sehen das Zitat wie zuvor.
        Assert.Equal("Von jemandem, den C blockiert", (await FindAsync(t.B, t.Chat, answer.Seq)).ReplyTo!.Text);
    }

    [Fact]
    public async Task A_quote_never_reveals_history_from_before_the_viewer_joined()
    {
        var t = await GroupAsync();
        var original = await SendAsync(t.A, t.Chat, "Alter Verlauf, den Spätere nicht sehen dürfen");
        await Task.Delay(60);
        var late = await SignedInAsync();
        await AddMemberAsync(t.Group, late, DateTime.UtcNow);
        await Task.Delay(60);
        var answer = await SendAsync(t.B, t.Chat, "Antwort danach", original.Id);

        var quote = (await FindAsync(late, t.Chat, answer.Seq)).ReplyTo!;

        Assert.True(quote.Unavailable);
        Assert.Equal(string.Empty, quote.Text);
        Assert.Equal(string.Empty, quote.SenderName);
        Assert.Equal(Guid.Empty, quote.SenderId);
        // Wer von Anfang an dabei ist, sieht es wie gewohnt.
        Assert.False((await FindAsync(t.C, t.Chat, answer.Seq)).ReplyTo!.Unavailable);
    }

    [Fact]
    public async Task Replaying_the_same_send_keeps_the_reply()
    {
        var t = await GroupAsync();
        var original = await SendAsync(t.A, t.Chat, "Frage");
        var clientId = Guid.NewGuid();
        var first = await t.B.Client.PostAsJsonAsync($"/api/conversations/{t.Chat}/messages", new SendMessageRequest(clientId, "Antwort", original.Id));
        var again = await t.B.Client.PostAsJsonAsync($"/api/conversations/{t.Chat}/messages", new SendMessageRequest(clientId, "Antwort", original.Id));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(original.Id, (await again.Content.ReadFromJsonAsync<MessageDto>())!.ReplyTo!.MessageId);
    }

    // --- Reaktionen --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reactions_are_counted_per_emoji_and_marked_as_mine_only_for_the_reactor()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Gute Nachricht");

        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        await ReactOkAsync(t.C, t.Chat, sent.Seq, Up);
        var forA = await ReactOkAsync(t.A, t.Chat, sent.Seq, Heart);

        Assert.Equal([new ReactionDto(Up, 2, false), new ReactionDto(Heart, 1, true)], forA);
        var seenByB = (await FindAsync(t.B, t.Chat, sent.Seq)).Reactions!;
        Assert.Equal([new ReactionDto(Up, 2, true), new ReactionDto(Heart, 1, false)], seenByB);
    }

    [Fact]
    public async Task Reactions_come_in_a_fixed_order_whatever_the_order_of_arrival()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");

        await ReactOkAsync(t.B, t.Chat, sent.Seq, Party);
        await ReactOkAsync(t.B, t.Chat, sent.Seq, Heart);
        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);

        Assert.Equal([Up, Heart, Party], (await FindAsync(t.C, t.Chat, sent.Seq)).Reactions!.Select(r => r.Emoji));
    }

    [Fact]
    public async Task Setting_the_same_reaction_twice_counts_once_and_removing_works()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");

        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        var twice = await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        var removed = await ReactOkAsync(t.B, t.Chat, sent.Seq, Up, active: false);
        var removedAgain = await ReactOkAsync(t.B, t.Chat, sent.Seq, Up, active: false);

        Assert.Equal([new ReactionDto(Up, 1, true)], twice);
        Assert.Empty(removed);
        Assert.Empty(removedAgain);
    }

    [Fact]
    public async Task One_person_can_use_several_different_emojis_on_a_message()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");

        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        var result = await ReactOkAsync(t.B, t.Chat, sent.Seq, Heart);

        Assert.Equal([new ReactionDto(Up, 1, true), new ReactionDto(Heart, 1, true)], result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("💩")]
    [InlineData("👍👍")]
    public async Task Emojis_outside_the_fixed_selection_are_rejected(string emoji)
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");

        Assert.Equal(HttpStatusCode.BadRequest, (await React(t.B, t.Chat, sent.Seq, emoji)).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_message_removes_its_reactions_and_blocks_new_ones()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Wird gelöscht");
        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        await Delete(t.A, t.Chat, sent.Seq);

        Assert.Equal(0, await WithDbAsync(db => db.MessageReactions.CountAsync()));
        Assert.Equal(HttpStatusCode.Conflict, (await React(t.C, t.Chat, sent.Seq, Up)).StatusCode);
        Assert.Empty((await FindAsync(t.B, t.Chat, sent.Seq)).Reactions!);
    }

    [Fact]
    public async Task Outsiders_unknown_messages_and_former_members_get_404()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");
        var outsider = await SignedInAsync();
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await React(outsider, t.Chat, sent.Seq, Up)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await React(t.B, t.Chat, 999, Up)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await React(t.C, t.Chat, sent.Seq, Up)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.Client.GetAsync($"/api/conversations/{t.Chat}/messages/{sent.Seq}/reactions")).StatusCode);
    }

    [Fact]
    public async Task Reactions_require_authentication()
    {
        var t = await GroupAsync();
        var anonymous = _factory.CreateClient();

        var response = await anonymous.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/1/reaction", new SetReactionRequest(Up, true));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Reactions_of_blocked_people_do_not_count_for_the_blocker_but_for_everyone_else()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");
        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        await ReactOkAsync(t.C, t.Chat, sent.Seq, Up);
        await t.A.Client.PutAsync($"/api/blocks/{t.B.UserId}", null);

        var forA = (await FindAsync(t.A, t.Chat, sent.Seq)).Reactions!;
        var forC = (await FindAsync(t.C, t.Chat, sent.Seq)).Reactions!;

        Assert.Equal([new ReactionDto(Up, 1, false)], forA);
        Assert.Equal([new ReactionDto(Up, 2, true)], forC);
    }

    [Fact]
    public async Task The_list_of_who_reacted_names_people_by_emoji_and_leaves_out_blocked_ones()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");
        await ReactOkAsync(t.B, t.Chat, sent.Seq, Up);
        await ReactOkAsync(t.C, t.Chat, sent.Seq, Up);
        await ReactOkAsync(t.C, t.Chat, sent.Seq, Heart);
        await t.A.Client.PutAsync($"/api/blocks/{t.B.UserId}", null);

        var all = (await t.C.Client.GetFromJsonAsync<List<ReactionDetailDto>>($"/api/conversations/{t.Chat}/messages/{sent.Seq}/reactions"))!;
        var withoutBlocked = (await t.A.Client.GetFromJsonAsync<List<ReactionDetailDto>>($"/api/conversations/{t.Chat}/messages/{sent.Seq}/reactions"))!;

        Assert.Equal([Up, Heart], all.Select(d => d.Emoji));
        Assert.Equal(2, all[0].People.Count);
        Assert.Contains(all[0].People, p => p.UserId == t.B.UserId);
        Assert.Equal([t.C.UserId], withoutBlocked[0].People.Select(p => p.UserId));
    }

    [Fact]
    public async Task A_message_without_reactions_has_an_empty_list_not_null()
    {
        var t = await GroupAsync();
        var sent = await SendAsync(t.A, t.Chat, "Text");

        Assert.Empty((await FindAsync(t.B, t.Chat, sent.Seq)).Reactions!);
    }

    [Fact]
    public async Task Reacting_is_not_possible_in_a_private_chat_that_became_read_only()
    {
        var t = await GroupAsync();
        var direct = await t.B.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(t.C.UserId));
        var chat = (await direct.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        var sent = await SendAsync(t.B, chat, "Nur wir");
        await t.C.Client.PutAsync($"/api/blocks/{t.B.UserId}", null);

        Assert.Equal(HttpStatusCode.Forbidden, (await React(t.C, chat, sent.Seq, Up)).StatusCode);
    }
}
