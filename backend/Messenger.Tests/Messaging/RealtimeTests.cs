using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Messenger.Application.Messaging;
using Messenger.Application.Matching;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Messaging;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Messaging;

/// <summary>Echtzeit über SignalR mit echten Hub-Verbindungen gegen die laufende Test-API.</summary>
public sealed class RealtimeTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new();
    private readonly List<HubConnection> _connections = [];
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
    private int _counter;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var connection in _connections)
        {
            await connection.DisposeAsync();
        }

        _factory.Dispose();
    }

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private sealed record Person(HttpClient Client, Guid UserId, string Token)
    {
        public ConcurrentQueue<(string Name, JsonElement Data)> Events { get; } = new();
        public HubConnection? Hub { get; set; }
    }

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
        return new Person(client, auth.User.Id, auth.AccessToken);
    }

    /// <summary>Verbindet die Person und sammelt alle Ereignisse in <see cref="Person.Events"/>.</summary>
    private async Task<Person> ConnectAsync(Person person)
    {
        var connection = BuildConnection(person.Token);
        foreach (var name in new[] { "MessageCreated", "MessageEdited", "MessageDeleted", "ReactionsChanged", "StatusChanged", "Typing", "ConversationChanged" })
        {
            connection.On<JsonElement>(name, data => person.Events.Enqueue((name, data)));
        }

        await connection.StartAsync();
        person.Hub = connection;
        _connections.Add(connection);
        return person;
    }

    private HubConnection BuildConnection(string? token) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/chat"), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult(token);
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                // Der Testserver kennt keine echten WebSockets. Long Polling nutzt dieselbe Anmeldung und Zustellung.
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

    private Task<Guid> AddGroupAsync() =>
        WithDbAsync(async db =>
        {
            var group = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group.Id;
        });

    private Task AddMemberAsync(Guid group, Person person, GroupRole role = GroupRole.Member) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = group, UserId = person.UserId, Role = role, JoinedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Gruppe mit drei Mitgliedern, jeweils verbunden, und ihrem Chat.</summary>
    private async Task<(Guid Group, Guid Chat, Person A, Person B, Person C)> TrioAsync()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        await AddMemberAsync(group, a, GroupRole.Admin);
        await AddMemberAsync(group, b);
        await AddMemberAsync(group, c);
        var chat = (await a.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        await ConnectAsync(a);
        await ConnectAsync(b);
        await ConnectAsync(c);
        return (group, chat, a, b, c);
    }

    private static Task<HttpResponseMessage> Send(Person person, Guid conversation, string body) =>
        person.Client.PostAsJsonAsync($"/api/conversations/{conversation}/messages", new SendMessageRequest(Guid.NewGuid(), body));

    private static Task<HttpResponseMessage> Read(Person person, Guid conversation, long upTo) =>
        person.Client.PostAsJsonAsync($"/api/conversations/{conversation}/read", new MarkSeqRequest(upTo));

    /// <summary>Wartet auf ein Ereignis mit dem Namen und gibt es zurück. Scheitert nach einigen Sekunden.</summary>
    private static async Task<JsonElement> NextAsync(Person person, string name, Func<JsonElement, bool>? where = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            foreach (var (n, data) in person.Events.ToArray())
            {
                if (n == name && (where is null || where(data)))
                {
                    return data;
                }
            }

            await Task.Delay(25);
        }

        throw new Xunit.Sdk.XunitException($"Ereignis „{name}“ ist nicht angekommen. Vorhanden: {string.Join(", ", person.Events.Select(e => e.Name))}");
    }

    /// <summary>Wartet kurz und prüft, dass kein Ereignis dieser Art ankommt.</summary>
    private static async Task NoneAsync(Person person, string name, Func<JsonElement, bool>? where = null)
    {
        await Task.Delay(700);
        Assert.DoesNotContain(person.Events.ToArray(), e => e.Name == name && (where is null || where(e.Data)));
    }

    private static Guid Id(JsonElement e, string property) => e.GetProperty(property).GetGuid();

    private Task BlockAsync(Person blocker, Person blocked) =>
        WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = blocker.UserId, BlockedUserId = blocked.UserId, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    // --- Anmeldung ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_connection_without_a_token_is_refused()
    {
        var connection = BuildConnection(null);
        _connections.Add(connection);

        await Assert.ThrowsAnyAsync<Exception>(() => connection.StartAsync());
    }

    [Fact]
    public async Task A_connection_with_a_garbage_token_is_refused()
    {
        var connection = BuildConnection("kein.gueltiges.token");
        _connections.Add(connection);

        await Assert.ThrowsAnyAsync<Exception>(() => connection.StartAsync());
    }

    [Fact]
    public async Task The_token_may_come_as_query_parameter_for_the_hub_but_nowhere_else()
    {
        var person = await SignedInAsync();
        var anonymous = _factory.CreateClient();

        var hub = await anonymous.PostAsync($"/hubs/chat/negotiate?negotiateVersion=1&access_token={person.Token}", null);
        var noToken = await anonymous.PostAsync("/hubs/chat/negotiate?negotiateVersion=1", null);
        // Auf normalen Endpunkten gilt der Query-Parameter nicht, sonst landeten Tokens in Zugriffsprotokollen.
        var api = await anonymous.GetAsync($"/api/profile/me?access_token={person.Token}");

        Assert.Equal(HttpStatusCode.OK, hub.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
    }

    // --- Nachrichten -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Archiving_tells_the_other_devices_of_the_same_person_and_nobody_else()
    {
        var t = await TrioAsync();
        var secondDevice = await ConnectAsync(new Person(t.A.Client, t.A.UserId, t.A.Token));

        var response = await t.A.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/archive", new SetConversationArchivedRequest(true));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var changed = await NextAsync(secondDevice, "ConversationChanged", e => e.GetProperty("reason").GetString() == "ListChanged");
        Assert.Equal(t.Chat, Id(changed, "conversationId"));
        await NoneAsync(t.B, "ConversationChanged", e => e.GetProperty("reason").GetString() == "ListChanged");
        await NoneAsync(t.C, "ConversationChanged", e => e.GetProperty("reason").GetString() == "ListChanged");
    }

    [Fact]
    public async Task A_message_that_brings_a_chat_back_tells_only_the_people_it_concerns()
    {
        var t = await TrioAsync();
        await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/archive", new SetConversationArchivedRequest(true));
        await NextAsync(t.B, "ConversationChanged", e => e.GetProperty("reason").GetString() == "ListChanged");
        var before = t.B.Events.Count(e => e.Name == "ConversationChanged");

        await Send(t.A, t.Chat, "Hallo");

        await NextAsync(t.B, "ConversationChanged", e => e.GetProperty("reason").GetString() == "ListChanged" && t.B.Events.Count(x => x.Name == "ConversationChanged") > before);
        await NoneAsync(t.C, "ConversationChanged", e => e.GetProperty("reason").GetString() == "ListChanged");
    }

    [Fact]
    public async Task A_file_message_announces_that_it_has_an_attachment_without_the_file()
    {
        var t = await TrioAsync();
        var form = new MultipartFormDataContent
        {
            { new StringContent(Guid.NewGuid().ToString()), "clientMessageId" },
            { new StringContent("Schau mal"), "caption" },
            { new ByteArrayContent(Samples.Png()), "file", "bild.png" },
        };

        var response = await t.B.Client.PostAsync($"/api/conversations/{t.Chat}/attachments", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await NextAsync(t.C, "MessageCreated");
        Assert.True(created.GetProperty("hasAttachment").GetBoolean());
        Assert.Equal("Schau mal", created.GetProperty("body").GetString());
        // Das Ereignis trägt weder Name noch Inhalt der Datei: Den Anhang lädt der Client über die gesicherte Schnittstelle.
        Assert.False(created.TryGetProperty("fileName", out _));
    }

    [Fact]
    public async Task A_plain_message_has_no_attachment_flag_set()
    {
        var t = await TrioAsync();

        await Send(t.B, t.Chat, "Nur Text");

        Assert.False((await NextAsync(t.C, "MessageCreated")).GetProperty("hasAttachment").GetBoolean());
    }

    [Fact]
    public async Task A_reply_announces_which_message_it_answers()
    {
        var t = await TrioAsync();
        var original = await (await Send(t.A, t.Chat, "Frage")).Content.ReadFromJsonAsync<MessageDto>();

        var response = await t.B.Client.PostAsJsonAsync($"/api/conversations/{t.Chat}/messages",
            new SendMessageRequest(Guid.NewGuid(), "Antwort", original!.Id));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await NextAsync(t.C, "MessageCreated", e => e.GetProperty("body").GetString() == "Antwort");
        Assert.Equal(original.Id, Id(created, "replyToMessageId"));
    }

    [Fact]
    public async Task A_reaction_reaches_every_member_without_telling_who_or_what()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.A, t.Chat, "Text")).Content.ReadFromJsonAsync<MessageDto>();

        var response = await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{sent!.Seq}/reaction", new SetReactionRequest("👍", true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var person in new[] { t.A, t.B, t.C })
        {
            var changed = await NextAsync(person, "ReactionsChanged");
            Assert.Equal(sent.Seq, changed.GetProperty("seq").GetInt64());
            Assert.False(changed.TryGetProperty("emoji", out _));
            Assert.False(changed.TryGetProperty("userId", out _));
        }
    }

    [Fact]
    public async Task Repeating_a_reaction_sends_no_second_event()
    {
        var t = await GroupOfThreeWithMessageAsync();
        await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{t.Seq}/reaction", new SetReactionRequest("👍", true));
        await NextAsync(t.A, "ReactionsChanged");
        var before = t.A.Events.Count(e => e.Name == "ReactionsChanged");

        await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{t.Seq}/reaction", new SetReactionRequest("👍", true));
        await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{t.Seq}/reaction", new SetReactionRequest("❤️", false));
        await Task.Delay(700);

        Assert.Equal(before, t.A.Events.Count(e => e.Name == "ReactionsChanged"));
    }

    private async Task<(Guid Chat, Person A, Person B, long Seq)> GroupOfThreeWithMessageAsync()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.A, t.Chat, "Text")).Content.ReadFromJsonAsync<MessageDto>();
        return (t.Chat, t.A, t.B, sent!.Seq);
    }

    [Fact]
    public async Task An_edit_reaches_every_member_with_the_new_text()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.B, t.Chat, "Treffen um 18 Uhr")).Content.ReadFromJsonAsync<MessageDto>();

        var response = await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{sent!.Seq}", new EditMessageRequest("Treffen um 19 Uhr"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var person in new[] { t.A, t.B, t.C })
        {
            var edited = await NextAsync(person, "MessageEdited");
            Assert.Equal(sent.Seq, edited.GetProperty("seq").GetInt64());
            Assert.Equal("Treffen um 19 Uhr", edited.GetProperty("body").GetString());
        }
    }

    [Fact]
    public async Task A_refused_edit_sends_nothing()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.B, t.Chat, "Original")).Content.ReadFromJsonAsync<MessageDto>();

        var response = await t.C.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{sent!.Seq}", new EditMessageRequest("Fremd"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await NoneAsync(t.A, "MessageEdited");
    }

    [Fact]
    public async Task A_deletion_reaches_every_member_without_the_text()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.B, t.Chat, "Geheim")).Content.ReadFromJsonAsync<MessageDto>();

        var response = await t.B.Client.DeleteAsync($"/api/conversations/{t.Chat}/messages/{sent!.Seq}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        foreach (var person in new[] { t.A, t.B, t.C })
        {
            var deleted = await NextAsync(person, "MessageDeleted");
            Assert.Equal(sent.Seq, deleted.GetProperty("seq").GetInt64());
            Assert.False(deleted.GetProperty("byModeration").GetBoolean());
            Assert.False(deleted.TryGetProperty("body", out _));
        }
    }

    [Fact]
    public async Task A_deletion_by_the_admin_is_marked_as_moderation()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.B, t.Chat, "Unpassend")).Content.ReadFromJsonAsync<MessageDto>();

        await t.A.Client.DeleteAsync($"/api/conversations/{t.Chat}/messages/{sent!.Seq}");

        var deleted = await NextAsync(t.C, "MessageDeleted");
        Assert.True(deleted.GetProperty("byModeration").GetBoolean());
    }

    [Fact]
    public async Task Someone_who_left_does_not_receive_edits_or_deletions()
    {
        var t = await TrioAsync();
        var sent = await (await Send(t.B, t.Chat, "Vor dem Austritt")).Content.ReadFromJsonAsync<MessageDto>();
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{sent!.Seq}", new EditMessageRequest("Neu"));
        await t.B.Client.DeleteAsync($"/api/conversations/{t.Chat}/messages/{sent.Seq}");

        await NextAsync(t.A, "MessageDeleted");
        await NoneAsync(t.C, "MessageEdited");
        await NoneAsync(t.C, "MessageDeleted");
    }

    [Fact]
    public async Task A_new_message_reaches_every_member_including_the_senders_other_devices()
    {
        var t = await TrioAsync();
        var secondDevice = await ConnectAsync(new Person(t.A.Client, t.A.UserId, t.A.Token));

        var response = await Send(t.A, t.Chat, "Hallo zusammen");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        foreach (var receiver in new[] { t.A, t.B, t.C, secondDevice })
        {
            var e = await NextAsync(receiver, "MessageCreated");
            Assert.Equal(t.Chat, Id(e, "conversationId"));
            Assert.Equal(1, e.GetProperty("seq").GetInt64());
            Assert.Equal(t.A.UserId, Id(e, "senderId"));
            Assert.Equal("Hallo zusammen", e.GetProperty("body").GetString());
            Assert.Equal("Testperson", e.GetProperty("senderName").GetString());
        }
    }

    [Fact]
    public async Task The_event_is_neutral_and_carries_no_personal_flags()
    {
        var t = await TrioAsync();

        await Send(t.A, t.Chat, "Hallo");
        var e = await NextAsync(t.B, "MessageCreated");

        // „von mir“, „blockiert“ und die Client-ID leitet jeder Client selbst ab oder holt sie per REST.
        Assert.False(e.TryGetProperty("isMine", out _));
        Assert.False(e.TryGetProperty("senderBlockedByMe", out _));
        Assert.False(e.TryGetProperty("clientMessageId", out _));
    }

    [Fact]
    public async Task Strangers_receive_nothing_even_when_connected()
    {
        var t = await TrioAsync();
        var stranger = await ConnectAsync(await SignedInAsync());

        await Send(t.A, t.Chat, "Geheim");
        await NextAsync(t.B, "MessageCreated");

        await NoneAsync(stranger, "MessageCreated");
    }

    [Fact]
    public async Task A_replayed_send_does_not_announce_the_message_twice()
    {
        var t = await TrioAsync();
        var clientId = Guid.NewGuid();

        await t.A.Client.PostAsJsonAsync($"/api/conversations/{t.Chat}/messages", new SendMessageRequest(clientId, "Einmal"));
        await t.A.Client.PostAsJsonAsync($"/api/conversations/{t.Chat}/messages", new SendMessageRequest(clientId, "Einmal"));
        await NextAsync(t.B, "MessageCreated");
        await Task.Delay(500);

        Assert.Single(t.B.Events.ToArray(), e => e.Name == "MessageCreated");
    }

    [Fact]
    public async Task Someone_who_left_stops_receiving_messages_at_once_even_with_the_connection_open()
    {
        var t = await TrioAsync();
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        await Send(t.A, t.Chat, "Nach dem Austritt");
        await NextAsync(t.B, "MessageCreated");

        await NoneAsync(t.C, "MessageCreated");
    }

    [Fact]
    public async Task Someone_who_was_removed_by_moderation_stops_receiving_messages_at_once()
    {
        var t = await TrioAsync();
        await t.B.Client.PostAsJsonAsync($"/api/groups/{t.Group}/members/{t.C.UserId}/report",
            new Messenger.Application.Safety.Dtos.ReportMemberRequest("Spam", null));
        var report = (await t.A.Client.GetFromJsonAsync<List<Messenger.Application.Safety.ReportDto>>($"/api/groups/{t.Group}/reports"))!.Single();

        await t.A.Client.PostAsJsonAsync($"/api/groups/{t.Group}/reports/{report.Id}/decision",
            new Messenger.Application.Safety.DecideReportRequest("Remove", null));
        await Send(t.A, t.Chat, "Nach der Entfernung");

        await NextAsync(t.B, "MessageCreated");
        await NoneAsync(t.C, "MessageCreated");
    }

    // --- Status ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reading_notifies_only_the_sender_of_the_read_messages()
    {
        var t = await TrioAsync();
        await Send(t.A, t.Chat, "Von Anna");
        await NextAsync(t.B, "MessageCreated");

        await Read(t.B, t.Chat, 1);

        var e = await NextAsync(t.A, "StatusChanged");
        Assert.Equal(t.Chat, Id(e, "conversationId"));
        Assert.Equal(t.B.UserId, Id(e, "readerId"));
        Assert.Equal(1, e.GetProperty("readSeq").GetInt64());
        Assert.Equal(1, e.GetProperty("deliveredSeq").GetInt64());
        // Cleo hat nichts geschrieben und erfährt nicht, wer was gelesen hat.
        await NoneAsync(t.C, "StatusChanged");
        await NoneAsync(t.B, "StatusChanged");
    }

    [Fact]
    public async Task Repeating_the_same_read_sends_no_second_event()
    {
        var t = await TrioAsync();
        await Send(t.A, t.Chat, "1");
        await Read(t.B, t.Chat, 1);
        await NextAsync(t.A, "StatusChanged");

        await Read(t.B, t.Chat, 1);
        await Task.Delay(500);

        Assert.Single(t.A.Events.ToArray(), e => e.Name == "StatusChanged");
    }

    [Fact]
    public async Task Someone_who_blocked_the_sender_does_not_trigger_a_status_event()
    {
        var t = await TrioAsync();
        await BlockAsync(t.C, t.A);
        await Send(t.A, t.Chat, "1");

        await Read(t.C, t.Chat, 1);

        await NoneAsync(t.A, "StatusChanged");
    }

    [Fact]
    public async Task Delivery_via_the_hub_is_stored_and_reported_to_the_sender()
    {
        var t = await TrioAsync();
        await Send(t.A, t.Chat, "1");

        var stored = await t.B.Hub!.InvokeAsync<bool>("MarkDelivered", t.Chat, 1L);

        Assert.True(stored);
        var e = await NextAsync(t.A, "StatusChanged");
        Assert.Equal(1, e.GetProperty("deliveredSeq").GetInt64());
        Assert.Equal(0, e.GetProperty("readSeq").GetInt64());
        var row = await WithDbAsync(db => db.ConversationMembers.SingleAsync(m => m.UserId == t.B.UserId));
        Assert.Equal(1, row.LastDeliveredSeq);
    }

    [Fact]
    public async Task Hub_delivery_refuses_strangers_and_negative_numbers()
    {
        var t = await TrioAsync();
        var stranger = await ConnectAsync(await SignedInAsync());

        Assert.False(await stranger.Hub!.InvokeAsync<bool>("MarkDelivered", t.Chat, 1L));
        Assert.False(await t.B.Hub!.InvokeAsync<bool>("MarkDelivered", t.Chat, -1L));
    }

    // --- Tippen ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Typing_reaches_the_others_but_not_the_typist()
    {
        var t = await TrioAsync();

        var sent = await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);

        Assert.True(sent);
        foreach (var other in new[] { t.A, t.C })
        {
            var e = await NextAsync(other, "Typing");
            Assert.Equal(t.B.UserId, Id(e, "userId"));
            Assert.Equal(t.Chat, Id(e, "conversationId"));
            Assert.Equal("Testperson", e.GetProperty("displayName").GetString());
        }

        await NoneAsync(t.B, "Typing");
    }

    [Fact]
    public async Task Someone_with_typing_switched_off_sends_no_typing()
    {
        var t = await TrioAsync();
        await t.B.Client.PutAsJsonAsync("/api/settings", new Messenger.Application.Profiles.UpdateSettingsRequest(true, false));

        var sent = await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);

        Assert.False(sent);
        await NoneAsync(t.A, "Typing");
        await NoneAsync(t.C, "Typing");
    }

    [Fact]
    public async Task Someone_with_typing_switched_off_does_not_see_the_typing_of_others()
    {
        var t = await TrioAsync();
        await t.C.Client.PutAsJsonAsync("/api/settings", new Messenger.Application.Profiles.UpdateSettingsRequest(true, false));

        var sent = await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);

        Assert.True(sent);
        await NextAsync(t.A, "Typing");
        await NoneAsync(t.C, "Typing");
    }

    [Fact]
    public async Task Typing_is_throttled_per_person_and_conversation()
    {
        var t = await TrioAsync();

        var first = await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);
        var second = await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);

        Assert.True(first);
        Assert.False(second);
        await NextAsync(t.A, "Typing");
        await Task.Delay(300);
        Assert.Single(t.A.Events.ToArray(), e => e.Name == "Typing");
    }

    [Fact]
    public async Task Typing_works_again_after_the_interval()
    {
        var t = await TrioAsync();
        await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);

        await Task.Delay(ChatEvents_Interval + TimeSpan.FromMilliseconds(300));

        Assert.True(await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat));
    }

    private static TimeSpan ChatEvents_Interval => Messenger.Infrastructure.Messaging.ChatEvents.TypingInterval;

    [Fact]
    public async Task Strangers_and_former_members_cannot_make_others_see_them_typing()
    {
        var t = await TrioAsync();
        var stranger = await ConnectAsync(await SignedInAsync());
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.False(await stranger.Hub!.InvokeAsync<bool>("Typing", t.Chat));
        Assert.False(await t.C.Hub!.InvokeAsync<bool>("Typing", t.Chat));
        await NoneAsync(t.A, "Typing");
    }

    [Fact]
    public async Task Someone_who_blocked_the_typist_does_not_see_the_typing_hint()
    {
        var t = await TrioAsync();
        await BlockAsync(t.C, t.B);

        await t.B.Hub!.InvokeAsync<bool>("Typing", t.Chat);

        await NextAsync(t.A, "Typing");
        await NoneAsync(t.C, "Typing");
    }

    [Fact]
    public async Task Typing_in_a_read_only_private_conversation_is_not_forwarded()
    {
        var a = await ConnectAsync(await SignedInAsync());
        var b = await ConnectAsync(await SignedInAsync());
        Guid chat;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            chat = await scope.ServiceProvider.GetRequiredService<IConversationProvisioner>()
                .EnsureDirectAsync(a.UserId, b.UserId, CancellationToken.None);
        }

        // Die beiden teilen keine Gruppe.
        Assert.False(await a.Hub!.InvokeAsync<bool>("Typing", chat));
        await NoneAsync(b, "Typing");
    }

    // --- Mitgliedschaft und Blockade ---------------------------------------------------------------------------

    [Fact]
    public async Task Leaving_tells_the_leaver_to_drop_the_chat_and_the_others_that_members_changed()
    {
        var t = await TrioAsync();

        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        var leaver = await NextAsync(t.C, "ConversationChanged");
        Assert.Equal("Revoked", leaver.GetProperty("reason").GetString());
        Assert.Equal(t.Group, Id(leaver, "groupId"));
        Assert.Equal(t.Chat, Id(leaver, "conversationId"));
        foreach (var other in new[] { t.A, t.B })
        {
            Assert.Equal("MembersChanged", (await NextAsync(other, "ConversationChanged")).GetProperty("reason").GetString());
        }
    }

    [Fact]
    public async Task Moderation_removal_tells_the_removed_person_to_drop_the_chat()
    {
        var t = await TrioAsync();
        await t.B.Client.PostAsJsonAsync($"/api/groups/{t.Group}/members/{t.C.UserId}/report",
            new Messenger.Application.Safety.Dtos.ReportMemberRequest("Spam", null));
        var report = (await t.A.Client.GetFromJsonAsync<List<Messenger.Application.Safety.ReportDto>>($"/api/groups/{t.Group}/reports"))!.Single();

        await t.A.Client.PostAsJsonAsync($"/api/groups/{t.Group}/reports/{report.Id}/decision",
            new Messenger.Application.Safety.DecideReportRequest("Remove", null));

        Assert.Equal("Revoked", (await NextAsync(t.C, "ConversationChanged")).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Being_assigned_to_a_group_by_the_matching_run_is_announced_to_the_new_member()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        var people = new List<Person>();
        for (var i = 0; i < 4; i++)
        {
            var person = await SignedInAsync();
            await WithDbAsync(async db =>
            {
                var number = ++_counter;
                db.UserInterests.AddRange(interests.Select(id => new UserInterest { UserId = person.UserId, InterestId = id, CreatedAt = Start }));
                db.MatchingPreferences.Add(new MatchingPreference
                {
                    UserId = person.UserId, GroupSize = GroupSizePreference.Medium, AllowAssignments = true,
                    OnboardingCompletedAt = Start.AddMinutes(number), UpdatedAt = Start,
                });
                await db.SaveChangesAsync();
                return 0;
            });
            people.Add(await ConnectAsync(person));
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
        }

        foreach (var person in people)
        {
            // Die Reihenfolge ist offen: Wer später in derselben Runde ankommt, hört vorher „MembersChanged“ der anderen.
            var e = await NextAsync(person, "ConversationChanged", x => x.GetProperty("reason").GetString() == "Joined");
            Assert.NotEqual(Guid.Empty, Id(e, "groupId"));
        }
    }

    [Fact]
    public async Task Blocking_notifies_only_the_blocker_and_only_if_a_private_conversation_exists()
    {
        var group = await AddGroupAsync();
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        await ConnectAsync(a);
        await ConnectAsync(b);
        Guid chat;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            chat = await scope.ServiceProvider.GetRequiredService<IConversationProvisioner>()
                .EnsureDirectAsync(a.UserId, b.UserId, CancellationToken.None);
        }

        await a.Client.PutAsync($"/api/blocks/{b.UserId}", null);

        var e = await NextAsync(a, "ConversationChanged");
        Assert.Equal("WritingChanged", e.GetProperty("reason").GetString());
        Assert.Equal(chat, Id(e, "conversationId"));
        await NoneAsync(b, "ConversationChanged");
    }

    // --- Mehrere Geräte ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_device_of_a_person_receives_the_event_and_events_stop_when_a_device_disconnects()
    {
        var t = await TrioAsync();
        var phone = await ConnectAsync(new Person(t.B.Client, t.B.UserId, t.B.Token));

        await Send(t.A, t.Chat, "Eins");
        await NextAsync(t.B, "MessageCreated");
        await NextAsync(phone, "MessageCreated");

        await phone.Hub!.StopAsync();
        await Send(t.A, t.Chat, "Zwei");

        await NextAsync(t.B, "MessageCreated", e => e.GetProperty("seq").GetInt64() == 2);
        Assert.DoesNotContain(phone.Events.ToArray(), e => e.Data.GetProperty("seq").GetInt64() == 2);
    }
}
