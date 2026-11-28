using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
using Messenger.Application.Messaging;
using Messenger.Application.Profiles;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Datenschutz-Einstellungen (ADR-007, Schritt 6): Lesebestätigungen, Tippanzeige, „Zuletzt online“.</summary>
public sealed class PrivacySettingsTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync(bool showLastSeen = false)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        await client.PutAsJsonAsync("/api/profile/me", new Messenger.Application.Profiles.Dtos.UpdateProfileRequest(
            "Testperson", null, "de", "Europe/Berlin", true, false, showLastSeen));
        return new Person(client, auth.User.Id);
    }

    /// <summary>Eine Gruppe mit diesen Personen. Gibt Gruppe und Chat zurück.</summary>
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

    private static async Task<long> SendAsync(Person who, Guid chat, string text)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!.Seq;
    }

    private static Task<HttpResponseMessage> Read(Person who, Guid chat, long upTo) =>
        who.Client.PostAsJsonAsync($"/api/conversations/{chat}/read", new MarkSeqRequest(upTo));

    private static async Task<MessageDto> StateAsync(Person sender, Guid chat, long seq) =>
        (await sender.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{chat}/messages"))!.Messages.Single(m => m.Seq == seq);

    private static async Task SetAsync(Person who, bool receipts = true, bool typing = true)
    {
        var response = await who.Client.PutAsJsonAsync("/api/settings", new UpdateSettingsRequest(receipts, typing));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // --- Die Einstellungen selbst ------------------------------------------------------------------------------

    [Fact]
    public async Task Everything_is_on_by_default()
    {
        var a = await SignedInAsync();

        var settings = await a.Client.GetFromJsonAsync<SettingsDto>("/api/settings");

        Assert.Equal(new SettingsDto(true, true), settings);
    }

    [Fact]
    public async Task Settings_are_saved_per_person()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();

        await SetAsync(a, receipts: false, typing: true);

        Assert.Equal(new SettingsDto(false, true), await a.Client.GetFromJsonAsync<SettingsDto>("/api/settings"));
        Assert.Equal(new SettingsDto(true, true), await b.Client.GetFromJsonAsync<SettingsDto>("/api/settings"));

        await SetAsync(a, receipts: true, typing: false);
        Assert.Equal(new SettingsDto(true, false), await a.Client.GetFromJsonAsync<SettingsDto>("/api/settings"));
    }

    [Fact]
    public async Task Settings_need_a_login()
    {
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PutAsJsonAsync("/api/settings", new UpdateSettingsRequest(true, true))).StatusCode);
    }

    // --- Lesebestätigungen -------------------------------------------------------------------------------------

    [Fact]
    public async Task Read_receipts_are_sent_by_default()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        var seq = await SendAsync(a, chat, "Hallo");

        await Read(b, chat, seq);

        var state = await StateAsync(a, chat, seq);
        Assert.Equal("Read", state.Status);
        Assert.Equal(1, state.ReadCount);
    }

    [Fact]
    public async Task Someone_without_read_receipts_shows_only_delivered_but_keeps_his_own_unread_count()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await SetAsync(b, receipts: false);
        var seq = await SendAsync(a, chat, "Hallo");

        await Read(b, chat, seq);

        var state = await StateAsync(a, chat, seq);
        Assert.Equal("Delivered", state.Status);
        Assert.Equal(0, state.ReadCount);
        // Für ihn selbst ist alles gelesen: Die Einstellung betrifft nur, was andere sehen.
        var list = (await b.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!;
        Assert.Equal(0, list.Conversations.Single().UnreadCount);
    }

    [Fact]
    public async Task Receipts_already_sent_stay_and_new_ones_stop()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        var first = await SendAsync(a, chat, "Eins");
        var second = await SendAsync(a, chat, "Zwei");

        await Read(b, chat, first);
        await SetAsync(b, receipts: false);
        await Read(b, chat, second);

        Assert.Equal("Read", (await StateAsync(a, chat, first)).Status);
        Assert.Equal("Delivered", (await StateAsync(a, chat, second)).Status);
    }

    [Fact]
    public async Task Switching_receipts_on_again_only_counts_from_the_next_reading()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await SetAsync(b, receipts: false);
        var first = await SendAsync(a, chat, "Eins");
        await Read(b, chat, first);
        await SetAsync(b, receipts: true);

        // Das Einschalten allein verrät nichts über früher Gelesenes.
        Assert.Equal("Delivered", (await StateAsync(a, chat, first)).Status);

        var second = await SendAsync(a, chat, "Zwei");
        await Read(b, chat, second);
        Assert.Equal("Read", (await StateAsync(a, chat, second)).Status);
    }

    [Fact]
    public async Task Someone_without_read_receipts_does_not_see_who_read_his_messages()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b);
        await SetAsync(a, receipts: false);
        var seq = await SendAsync(a, chat, "Hallo");

        await Read(b, chat, seq);

        var state = await StateAsync(a, chat, seq);
        Assert.Equal("Delivered", state.Status);
        Assert.Equal(0, state.ReadCount);
        var receipts = (await a.Client.GetFromJsonAsync<MessageReceiptsDto>($"/api/conversations/{chat}/messages/{seq}/receipts"))!;
        Assert.Empty(receipts.ReadBy);
        Assert.Equal(1, receipts.DeliveredOnly.Count);
    }

    [Fact]
    public async Task In_a_group_one_person_without_receipts_keeps_the_message_at_delivered()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        var (_, chat) = await GroupWithAsync(a, b, c);
        await SetAsync(c, receipts: false);
        var seq = await SendAsync(a, chat, "Hallo zusammen");

        await Read(b, chat, seq);
        await Read(c, chat, seq);

        var state = await StateAsync(a, chat, seq);
        Assert.Equal("Delivered", state.Status);
        Assert.Equal(1, state.ReadCount);
        Assert.Equal(2, state.RecipientCount);
    }

    // --- Zuletzt online ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Last_online_is_shown_only_for_those_who_allowed_it_and_only_by_day()
    {
        var viewer = await SignedInAsync();
        var open = await SignedInAsync(showLastSeen: true);
        var closed = await SignedInAsync(showLastSeen: false);
        var (group, _) = await GroupWithAsync(viewer, open, closed);

        var detail = (await viewer.Client.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{group}"))!;

        var shown = detail.Members.Single(m => m.UserId == open.UserId);
        Assert.NotNull(shown.LastSeenDay);
        Assert.Equal(DateTime.UtcNow.Date, shown.LastSeenDay!.Value.Date);
        Assert.Equal(TimeSpan.Zero, shown.LastSeenDay.Value.TimeOfDay);
        Assert.Null(detail.Members.Single(m => m.UserId == closed.UserId).LastSeenDay);
        Assert.Null(detail.Members.Single(m => m.IsMe).LastSeenDay);
    }
}
