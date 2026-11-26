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

/// <summary>Private Unterhaltungen: starten, Sichtbarkeit, Schreibschutz und „Ihr kennt euch aus …“.</summary>
public sealed class PrivateConversationTests : IDisposable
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

    private Task<Guid> AddGroupAsync(string name = "Testgruppe") =>
        WithDbAsync(async db =>
        {
            var group = new Group { Name = name, TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group.Id;
        });

    private Task AddMemberAsync(Guid group, Person person, GroupMemberStatus status = GroupMemberStatus.Active) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = group, UserId = person.UserId, Role = GroupRole.Member, Status = status, JoinedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Zwei Personen in einer gemeinsamen Gruppe.</summary>
    private async Task<(Guid Group, Person A, Person B)> PairAsync(string groupName = "Testgruppe")
    {
        var group = await AddGroupAsync(groupName);
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        return (group, a, b);
    }

    private static Task<HttpResponseMessage> StartChat(Person who, Guid other) =>
        who.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(other));

    private static async Task<Guid> StartedAsync(Person who, Guid other)
    {
        var response = await StartChat(who, other);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
    }

    private static Task<HttpResponseMessage> Send(Person who, Guid conversation, string body) =>
        who.Client.PostAsJsonAsync($"/api/conversations/{conversation}/messages", new SendMessageRequest(Guid.NewGuid(), body));

    private static async Task<ConversationListDto> ListAsync(Person who) =>
        (await who.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!;

    private Task BlockAsync(Person blocker, Person blocked) =>
        WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = blocker.UserId, BlockedUserId = blocked.UserId, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task LeaveGroupAsync(Guid group, Person person) =>
        WithDbAsync(async db =>
        {
            (await db.GroupMembers.SingleAsync(m => m.GroupId == group && m.UserId == person.UserId)).Status = GroupMemberStatus.Left;
            await db.SaveChangesAsync();
            return 0;
        });

    // --- Starten -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task People_from_a_shared_group_can_start_a_private_conversation()
    {
        var (_, a, b) = await PairAsync();

        var id = await StartedAsync(a, b.UserId);

        var conversation = await WithDbAsync(db => db.Conversations.SingleAsync(c => c.Id == id));
        Assert.Equal(ConversationType.Direct, conversation.Type);
        Assert.Equal(a.UserId, conversation.InitiatorId);
    }

    [Fact]
    public async Task Starting_is_idempotent_for_both_people_and_for_parallel_requests()
    {
        var (_, a, b) = await PairAsync();

        var ids = await Task.WhenAll(
            StartedAsync(a, b.UserId), StartedAsync(b, a.UserId), StartedAsync(a, b.UserId), StartedAsync(b, a.UserId));

        Assert.Single(ids.Distinct());
        Assert.Equal(1, await WithDbAsync(db => db.Conversations.CountAsync(c => c.Type == ConversationType.Direct)));
    }

    [Fact]
    public async Task Nobody_can_start_a_conversation_with_themselves()
    {
        var (_, a, _) = await PairAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await StartChat(a, a.UserId)).StatusCode);
    }

    [Fact]
    public async Task People_without_a_shared_group_and_unknown_people_get_the_same_404()
    {
        var (_, a, _) = await PairAsync();
        var stranger = await SignedInAsync();

        var existing = await StartChat(a, stranger.UserId);
        var unknown = await StartChat(a, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, existing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal(0, await WithDbAsync(db => db.Conversations.CountAsync(c => c.Type == ConversationType.Direct)));
    }

    [Theory]
    [InlineData(GroupMemberStatus.Left)]
    [InlineData(GroupMemberStatus.Removed)]
    public async Task Someone_who_is_no_longer_in_the_shared_group_cannot_be_written_to(GroupMemberStatus status)
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync();
        var gone = await SignedInAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, gone, status);

        Assert.Equal(HttpStatusCode.NotFound, (await StartChat(a, gone.UserId)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_block_in_either_direction_prevents_starting_and_looks_like_any_other_refusal(bool blockerStarts)
    {
        var (_, a, b) = await PairAsync();
        await (blockerStarts ? BlockAsync(a, b) : BlockAsync(b, a));
        var stranger = await SignedInAsync();

        var blocked = await StartChat(a, b.UserId);
        var noGroup = await StartChat(a, stranger.UserId);

        Assert.Equal(HttpStatusCode.NotFound, blocked.StatusCode);
        Assert.Equal(await blocked.Content.ReadAsStringAsync(), await noGroup.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_existing_conversation_can_still_be_opened_after_the_shared_group_is_gone()
    {
        var (group, a, b) = await PairAsync();
        var id = await StartedAsync(a, b.UserId);
        await LeaveGroupAsync(group, b);

        Assert.Equal(id, await StartedAsync(a, b.UserId));
        Assert.Equal(id, await StartedAsync(b, a.UserId));
    }

    [Fact]
    public async Task Starting_requires_authentication()
    {
        var (_, _, b) = await PairAsync();

        var response = await _factory.CreateClient().PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(b.UserId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // --- Schreiben ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Both_people_can_write_and_the_other_sees_it_in_the_history()
    {
        var (_, a, b) = await PairAsync();
        var id = await StartedAsync(a, b.UserId);

        Assert.Equal(HttpStatusCode.Created, (await Send(a, id, "Hallo Ben")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Send(b, id, "Hallo Anna")).StatusCode);

        var page = (await b.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{id}/messages"))!;
        Assert.Equal(["Hallo Ben", "Hallo Anna"], page.Messages.Select(m => m.Body));
        Assert.Equal([false, true], page.Messages.Select(m => m.IsMine));
    }

    [Fact]
    public async Task Third_parties_cannot_read_or_write_in_a_private_conversation()
    {
        var (group, a, b) = await PairAsync();
        var third = await SignedInAsync();
        await AddMemberAsync(group, third);
        var id = await StartedAsync(a, b.UserId);

        Assert.Equal(HttpStatusCode.NotFound, (await Send(third, id, "Mitgelesen")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await third.Client.GetAsync($"/api/conversations/{id}/messages")).StatusCode);
    }

    [Fact]
    public async Task After_the_group_is_gone_the_history_stays_but_writing_is_refused_for_both()
    {
        var (group, a, b) = await PairAsync();
        var id = await StartedAsync(a, b.UserId);
        await Send(a, id, "Vorher");
        await LeaveGroupAsync(group, b);

        Assert.Equal(HttpStatusCode.Forbidden, (await Send(a, id, "Nachher")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(b, id, "Nachher")).StatusCode);
        Assert.Single((await a.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{id}/messages"))!.Messages);
        Assert.False((await ListAsync(a)).Conversations.Single(c => c.Id == id).CanWrite);
        Assert.False((await ListAsync(b)).Conversations.Single(c => c.Id == id).CanWrite);
    }

    [Fact]
    public async Task A_block_after_the_start_makes_the_conversation_read_only_with_the_same_message_as_a_missing_group()
    {
        var (group, a, b) = await PairAsync();
        var blockedChat = await StartedAsync(a, b.UserId);
        await BlockAsync(a, b);

        var c = await SignedInAsync();
        var d = await SignedInAsync();
        var otherGroup = await AddGroupAsync("Andere");
        await AddMemberAsync(otherGroup, c);
        await AddMemberAsync(otherGroup, d);
        var goneChat = await StartedAsync(c, d.UserId);
        await LeaveGroupAsync(otherGroup, d);

        var blocked = await Send(b, blockedChat, "Hallo");
        var gone = await Send(c, goneChat, "Hallo");

        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal(await blocked.Content.ReadAsStringAsync(), await gone.Content.ReadAsStringAsync());
        _ = group;
    }

    // --- Chat-Liste --------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_empty_conversation_is_only_visible_to_the_person_who_opened_it()
    {
        var (_, a, b) = await PairAsync();
        var id = await StartedAsync(a, b.UserId);

        Assert.Contains((await ListAsync(a)).Conversations, c => c.Id == id);
        Assert.DoesNotContain((await ListAsync(b)).Conversations, c => c.Id == id);
    }

    [Fact]
    public async Task With_the_first_message_the_conversation_appears_for_the_other_person()
    {
        var (_, a, b) = await PairAsync();
        var id = await StartedAsync(a, b.UserId);

        await Send(a, id, "Hallo Ben");

        var item = (await ListAsync(b)).Conversations.Single(c => c.Id == id);
        Assert.Equal(1, item.UnreadCount);
        Assert.Equal("Hallo Ben", item.LastMessage!.Body);
    }

    [Fact]
    public async Task Conversations_without_an_initiator_stay_visible_for_both()
    {
        var (_, a, b) = await PairAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var id = await scope.ServiceProvider.GetRequiredService<IConversationProvisioner>()
            .EnsureDirectAsync(a.UserId, b.UserId, CancellationToken.None);

        Assert.Contains((await ListAsync(a)).Conversations, c => c.Id == id);
        Assert.Contains((await ListAsync(b)).Conversations, c => c.Id == id);
    }

    [Fact]
    public async Task The_list_shows_where_the_two_know_each_other_from()
    {
        var (_, a, b) = await PairAsync("Zeichnen & Musik");
        var id = await StartedAsync(a, b.UserId);

        var item = (await ListAsync(a)).Conversations.Single(c => c.Id == id);

        Assert.Equal("Zeichnen & Musik", item.SharedGroupName);
        Assert.Null((await ListAsync(a)).Conversations.FirstOrDefault(c => c.Type == "Group")?.SharedGroupName);
    }

    [Fact]
    public async Task With_several_shared_groups_the_alphabetically_first_is_named_and_none_after_leaving_all()
    {
        var (group, a, b) = await PairAsync("Zebra");
        var second = await AddGroupAsync("Alpha");
        await AddMemberAsync(second, a);
        await AddMemberAsync(second, b);
        var id = await StartedAsync(a, b.UserId);

        Assert.Equal("Alpha", (await ListAsync(a)).Conversations.Single(c => c.Id == id).SharedGroupName);

        await LeaveGroupAsync(group, b);
        await LeaveGroupAsync(second, b);
        Assert.Null((await ListAsync(a)).Conversations.Single(c => c.Id == id).SharedGroupName);
    }

    [Fact]
    public async Task Initiator_is_removed_gracefully_when_the_account_is_gone_from_the_data()
    {
        var (_, a, b) = await PairAsync();
        var id = await StartedAsync(a, b.UserId);

        await WithDbAsync(async db =>
        {
            var conversation = await db.Conversations.SingleAsync(c => c.Id == id);
            conversation.InitiatorId = null;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Contains((await ListAsync(b)).Conversations, c => c.Id == id);
    }
}
