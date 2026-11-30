using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Auth.Dtos;
using Messenger.Application.Messaging;
using Messenger.Application.Push;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Push;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Web Push (ADR-007, Schritt 7): Abonnements, Zustellung an die Richtigen und nie der Nachrichtentext.</summary>
public sealed class PushTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
    private const string Key = "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM";

    public void Dispose() => _factory.Dispose();

    private RecordingPushSender Sender => _factory.Services.GetRequiredService<RecordingPushSender>();

    private sealed record Person(HttpClient Client, Guid UserId, string Name);

    private sealed record ConversationIdBody(Guid ConversationId);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync(string name = "Testperson")
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        await client.PutAsJsonAsync("/api/profile/me", new Messenger.Application.Profiles.Dtos.UpdateProfileRequest(
            name, null, "de", "Europe/Berlin", true, false, false));
        return new Person(client, auth.User.Id, name);
    }

    private async Task<(Guid Group, Guid Chat)> GroupWithAsync(string groupName, params Person[] members)
    {
        var group = await WithDbAsync(async db =>
        {
            var g = new Group { Name = groupName, TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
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

    private static string NewEndpoint() => $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid():N}";

    private static Task<HttpResponseMessage> Subscribe(Person who, string endpoint, string p256dh = Key, string auth = "tBHItJI5svbpez7KI4CCXg") =>
        who.Client.PutAsJsonAsync("/api/push/subscription", new SubscribePushRequest(endpoint, new PushKeys(p256dh, auth)));

    private async Task<string> SubscribedAsync(Person who)
    {
        var endpoint = NewEndpoint();
        Assert.Equal(HttpStatusCode.NoContent, (await Subscribe(who, endpoint)).StatusCode);
        return endpoint;
    }

    private static async Task SendAsync(Person who, Guid chat, string text)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>Wartet, bis die Warteschlange abgearbeitet ist. Sie arbeitet der Reihe nach: Ist die letzte Marke da, sind alle davor durch.</summary>
    private async Task FlushAsync()
    {
        var a = await SignedInAsync("Marke A");
        var b = await SignedInAsync("Marke B");
        var (_, chat) = await GroupWithAsync("Marke", a, b);
        var endpoint = await SubscribedAsync(b);
        await SendAsync(a, chat, "Marke");
        await WaitForAsync(() => Sender.Sent.Any(s => s.Target.Endpoint == endpoint));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(100);
        }

        Assert.True(condition(), "Die Bedingung wurde nicht rechtzeitig erfüllt.");
    }

    private Task<int> SubscriptionCountAsync(string endpoint) =>
        WithDbAsync(db => db.PushSubscriptions.CountAsync(s => s.Endpoint == endpoint));

    // --- Konfiguration und Abonnement --------------------------------------------------------------------------

    [Fact]
    public async Task The_server_offers_its_public_key_when_push_is_set_up()
    {
        var a = await SignedInAsync();

        var config = await a.Client.GetFromJsonAsync<PushConfigDto>("/api/push/config");

        Assert.True(config!.Enabled);
        Assert.Equal(ApiFactory.TestPushKeys.PublicKey, config.PublicKey);
    }

    [Fact]
    public void Without_keys_push_is_off_and_nothing_is_queued()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new PushOptions());
        var queue = new PushQueue(options);

        queue.Enqueue(new PushJob(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

        Assert.False(options.Value.Enabled);
        Assert.False(queue.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Push_endpoints_need_a_login()
    {
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/push/config")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PutAsJsonAsync("/api/push/subscription", new SubscribePushRequest(NewEndpoint(), new PushKeys(Key, Key)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/push/test", null)).StatusCode);
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc")]
    [InlineData("https://evil.example.com/fcm/send/abc")]
    [InlineData("https://fcm.googleapis.com.evil.example.com/x")]
    [InlineData("https://127.0.0.1/x")]
    [InlineData("https://localhost/x")]
    [InlineData("https://user:pw@fcm.googleapis.com/x")]
    [InlineData("ftp://fcm.googleapis.com/x")]
    [InlineData("kein-url")]
    [InlineData("")]
    public async Task Only_https_addresses_of_known_push_services_are_accepted(string endpoint)
    {
        var a = await SignedInAsync();

        var response = await Subscribe(a, endpoint);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc")]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc")]
    [InlineData("https://web.push.apple.com/abc")]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=abc")]
    public void Known_push_services_are_allowed(string endpoint) =>
        Assert.True(PushService.IsAllowedEndpoint(endpoint, new PushOptions().AllowedHosts));

    [Theory]
    [InlineData("")]
    [InlineData("mit Leerzeichen")]
    [InlineData("mit+plus/und/slash=")]
    public async Task Invalid_keys_are_rejected(string key)
    {
        var a = await SignedInAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Subscribe(a, NewEndpoint(), p256dh: key)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Subscribe(a, NewEndpoint(), auth: key)).StatusCode);
    }

    [Fact]
    public async Task Subscribing_twice_changes_nothing_and_a_new_address_replaces_the_old_one_of_the_device()
    {
        var a = await SignedInAsync();
        var first = await SubscribedAsync(a);

        Assert.Equal(HttpStatusCode.NoContent, (await Subscribe(a, first)).StatusCode);
        Assert.Equal(1, await SubscriptionCountAsync(first));

        var second = await SubscribedAsync(a);
        Assert.Equal(0, await SubscriptionCountAsync(first));
        Assert.Equal(1, await SubscriptionCountAsync(second));
    }

    [Fact]
    public async Task Another_person_signing_in_at_the_same_browser_takes_over_the_subscription()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var endpoint = await SubscribedAsync(a);

        Assert.Equal(HttpStatusCode.NoContent, (await Subscribe(b, endpoint)).StatusCode);

        var owner = await WithDbAsync(db => db.PushSubscriptions.Where(s => s.Endpoint == endpoint).Select(s => s.UserId).SingleAsync());
        Assert.Equal(b.UserId, owner);
    }

    [Fact]
    public async Task Unsubscribing_removes_only_my_own_subscription()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var mine = await SubscribedAsync(a);
        var theirs = await SubscribedAsync(b);

        await a.Client.PostAsJsonAsync("/api/push/subscription/remove", new UnsubscribePushRequest(theirs));
        Assert.Equal(1, await SubscriptionCountAsync(theirs));

        var response = await a.Client.PostAsJsonAsync("/api/push/subscription/remove", new UnsubscribePushRequest(mine));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await SubscriptionCountAsync(mine));
        // Wer nichts abonniert hat, bekommt trotzdem Erfolg.
        Assert.Equal(HttpStatusCode.NoContent,
            (await a.Client.PostAsJsonAsync("/api/push/subscription/remove", new UnsubscribePushRequest(mine))).StatusCode);
    }

    // --- Testmitteilung ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_test_message_goes_to_my_device_and_names_no_chat()
    {
        var a = await SignedInAsync();
        var endpoint = await SubscribedAsync(a);

        var response = await a.Client.PostAsync("/api/push/test", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var (target, payload) = Assert.Single(Sender.Sent);
        Assert.Equal(endpoint, target.Endpoint);
        Assert.Equal("test", payload.Kind);
        Assert.Null(payload.ConversationId);
    }

    [Fact]
    public async Task The_test_message_follows_the_language_of_the_request()
    {
        var a = await SignedInAsync();
        await SubscribedAsync(a);

        await a.Client.PostAsync("/api/push/test", null);
        a.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        await a.Client.PostAsync("/api/push/test", null);

        var sent = Sender.Sent.Select(s => s.Payload).ToList();
        Assert.Equal(2, sent.Count);
        Assert.Equal(("Mitteilungen sind eingeschaltet", "de"), (sent[0].Title, sent[0].Lang));
        Assert.Equal(("Notifications are on", "en"), (sent[1].Title, sent[1].Lang));
    }

    [Fact]
    public async Task A_group_message_notification_uses_the_language_from_each_profile()
    {
        var a = await SignedInAsync("Absender");
        var german = await SignedInAsync("Deutsch");
        var english = await SignedInAsync("English");
        await english.Client.PutAsJsonAsync("/api/profile/me", new Messenger.Application.Profiles.Dtos.UpdateProfileRequest(
            "English", null, "en", "Europe/London", true, false, false));
        var (_, chat) = await GroupWithAsync("Sprachgruppe", a, german, english);
        var germanEndpoint = await SubscribedAsync(german);
        var englishEndpoint = await SubscribedAsync(english);

        await SendAsync(a, chat, "Hallo zusammen");
        await WaitForAsync(() => Sender.Sent.Count(s => s.Target.Endpoint == germanEndpoint || s.Target.Endpoint == englishEndpoint) == 2);

        var forGerman = Sender.Sent.Single(s => s.Target.Endpoint == germanEndpoint).Payload;
        var forEnglish = Sender.Sent.Single(s => s.Target.Endpoint == englishEndpoint).Payload;
        Assert.Equal(("de", "Neue Nachricht in Sprachgruppe"), (forGerman.Lang, forGerman.Title));
        Assert.Equal(("en", "New message in Sprachgruppe"), (forEnglish.Lang, forEnglish.Title));
        Assert.DoesNotContain("Hallo zusammen", forEnglish.Title);
    }

    [Fact]
    public async Task A_test_without_subscription_is_not_found_and_an_expired_one_is_removed()
    {
        var a = await SignedInAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await a.Client.PostAsync("/api/push/test", null)).StatusCode);

        var endpoint = await SubscribedAsync(a);
        Sender.GoneEndpoints[endpoint] = true;

        Assert.Equal(HttpStatusCode.NotFound, (await a.Client.PostAsync("/api/push/test", null)).StatusCode);
        Assert.Equal(0, await SubscriptionCountAsync(endpoint));
    }

    // --- Wer eine Mitteilung bekommt ---------------------------------------------------------------------------

    [Fact]
    public async Task A_new_group_message_reaches_the_other_members_with_the_chat_name_but_never_the_text()
    {
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        var c = await SignedInAsync("Cleo");
        var (_, chat) = await GroupWithAsync("Wandergruppe", a, b, c);
        var forB = await SubscribedAsync(b);
        var forC = await SubscribedAsync(c);

        await SendAsync(a, chat, "Das Passwort der Kasse ist Zitrone");
        await WaitForAsync(() => Sender.Sent.Count >= 2);

        var sent = Sender.Sent.ToList();
        Assert.Equal(new[] { forB, forC }.Order().ToList(), sent.Select(s => s.Target.Endpoint).Order().ToList());
        foreach (var (_, payload) in sent)
        {
            Assert.Equal("message", payload.Kind);
            Assert.Equal("Neue Nachricht in Wandergruppe", payload.Title);
            Assert.Equal(chat, payload.ConversationId);
            Assert.DoesNotContain("Zitrone", payload.Title);
        }
    }

    [Fact]
    public async Task The_sender_gets_no_message_about_his_own_message()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Gruppe", a, b);
        var forA = await SubscribedAsync(a);

        await SendAsync(a, chat, "Hallo");
        await FlushAsync();

        Assert.DoesNotContain(Sender.Sent, s => s.Target.Endpoint == forA);
    }

    [Fact]
    public async Task Muted_chats_blockers_and_people_who_left_get_nothing()
    {
        var a = await SignedInAsync("Anna");
        var muted = await SignedInAsync("Mia");
        var blocker = await SignedInAsync("Bo");
        var left = await SignedInAsync("Lea");
        var open = await SignedInAsync("Ole");
        var (group, chat) = await GroupWithAsync("Gruppe", a, muted, blocker, left, open);
        var forMuted = await SubscribedAsync(muted);
        var forBlocker = await SubscribedAsync(blocker);
        var forLeft = await SubscribedAsync(left);
        var forOpen = await SubscribedAsync(open);
        await muted.Client.PutAsJsonAsync($"/api/groups/{group}/mute", new Messenger.Application.Groups.Dtos.SetMutedRequest(true));
        await blocker.Client.PutAsync($"/api/blocks/{a.UserId}", null);
        Assert.True((await left.Client.PostAsync($"/api/groups/{group}/leave", null)).IsSuccessStatusCode);

        await SendAsync(a, chat, "Hallo zusammen");
        await WaitForAsync(() => Sender.Sent.Any(s => s.Target.Endpoint == forOpen));
        await FlushAsync();

        var endpoints = Sender.Sent.Select(s => s.Target.Endpoint).ToList();
        Assert.Contains(forOpen, endpoints);
        Assert.DoesNotContain(forMuted, endpoints);
        Assert.DoesNotContain(forBlocker, endpoints);
        Assert.DoesNotContain(forLeft, endpoints);
    }

    [Fact]
    public async Task A_private_message_names_the_sender_and_respects_muting()
    {
        var a = await SignedInAsync("Anna");
        var b = await SignedInAsync("Ben");
        await GroupWithAsync("Gemeinsam", a, b);
        var direct = (await (await a.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(b.UserId)))
            .Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        var forB = await SubscribedAsync(b);

        await SendAsync(a, direct, "Hallo Ben");
        await WaitForAsync(() => Sender.Sent.Any(s => s.Target.Endpoint == forB));
        Assert.Equal("Neue Nachricht von Anna", Sender.Sent.Single(s => s.Target.Endpoint == forB).Payload.Title);

        while (Sender.Sent.TryDequeue(out _))
        {
        }

        Assert.Equal(HttpStatusCode.NoContent,
            (await b.Client.PutAsJsonAsync($"/api/conversations/{direct}/mute", new Messenger.Application.Groups.Dtos.SetMutedRequest(true))).StatusCode);
        await SendAsync(a, direct, "Noch eine");
        await FlushAsync();

        Assert.DoesNotContain(Sender.Sent, s => s.Target.Endpoint == forB);
    }

    [Fact]
    public async Task An_expired_subscription_is_removed_when_a_message_cannot_be_delivered()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Gruppe", a, b);
        var endpoint = await SubscribedAsync(b);
        Sender.GoneEndpoints[endpoint] = true;

        await SendAsync(a, chat, "Hallo");

        await WaitForAsync(() => Sender.Sent.Any(s => s.Target.Endpoint == endpoint));
        for (var i = 0; i < 50 && await SubscriptionCountAsync(endpoint) > 0; i++)
        {
            await Task.Delay(100);
        }

        Assert.Equal(0, await SubscriptionCountAsync(endpoint));
    }

    [Fact]
    public async Task A_logged_out_or_revoked_device_loses_its_subscription()
    {
        var a = await SignedInAsync();
        var endpoint = await SubscribedAsync(a);
        var deviceId = await WithDbAsync(db => db.PushSubscriptions.Where(s => s.Endpoint == endpoint).Select(s => s.DeviceId).SingleAsync());

        var response = await a.Client.DeleteAsync($"/api/devices/{deviceId}");

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(0, await SubscriptionCountAsync(endpoint));
    }
}
