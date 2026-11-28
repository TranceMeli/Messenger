using System.Collections.Concurrent;
using Messenger.Application.Push;

namespace Messenger.Tests.Infrastructure;

/// <summary>Ersetzt den echten Versand in den Tests: merkt sich jede Mitteilung, statt sie ins Netz zu schicken.</summary>
public sealed class RecordingPushSender : IPushSender
{
    public ConcurrentQueue<(PushTarget Target, PushPayload Payload)> Sent { get; } = new();

    /// <summary>Adressen, für die der „Push-Dienst“ meldet, das Abonnement gebe es nicht mehr.</summary>
    public ConcurrentDictionary<string, bool> GoneEndpoints { get; } = new();

    public Task<PushOutcome> SendAsync(PushTarget target, PushPayload payload, CancellationToken ct)
    {
        Sent.Enqueue((target, payload));
        return Task.FromResult(GoneEndpoints.ContainsKey(target.Endpoint) ? PushOutcome.Gone : PushOutcome.Delivered);
    }
}
