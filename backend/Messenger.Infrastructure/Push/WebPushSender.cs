using Messenger.Application.Push;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebPush;

namespace Messenger.Infrastructure.Push;

/// <summary>Verschickt Mitteilungen mit VAPID über die Bibliothek WebPush. Der Inhalt wird für den Browser verschlüsselt.</summary>
public sealed class WebPushSender(IOptions<PushOptions> options, ILogger<WebPushSender> logger) : IPushSender, IDisposable
{
    // Eine Verbindung für alle. Das Zeitlimit hält einen hängenden Push-Dienst davon ab, die Warteschlange zu blockieren.
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public async Task<PushOutcome> SendAsync(PushTarget target, PushPayload payload, CancellationToken ct)
    {
        var o = options.Value;
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            v = 1,
            kind = payload.Kind,
            title = payload.Title,
            lang = payload.Lang,
            conversationId = payload.ConversationId,
            url = payload.ConversationId is { } id ? $"/chat/{id}" : "/chats",
        }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        try
        {
            using var client = new WebPushClient(_http);
            await client.SendNotificationAsync(
                new WebPush.PushSubscription(target.Endpoint, target.P256dh, target.Auth), json,
                new Dictionary<string, object>
                {
                    ["vapidDetails"] = new VapidDetails(o.Subject, o.PublicKey, o.PrivateKey),
                    ["TTL"] = o.TimeToLiveSeconds,
                }, ct);
            return PushOutcome.Delivered;
        }
        catch (WebPushException e) when (e.StatusCode is System.Net.HttpStatusCode.Gone or System.Net.HttpStatusCode.NotFound)
        {
            return PushOutcome.Gone;
        }
        catch (Exception e) when (e is WebPushException or HttpRequestException or TaskCanceledException)
        {
            // Der Endpunkt und die Schlüssel stehen bewusst nicht im Protokoll.
            logger.LogWarning("Mitteilung nicht zugestellt: {Error}", e.Message);
            return PushOutcome.Failed;
        }
    }

    public void Dispose() => _http.Dispose();
}
