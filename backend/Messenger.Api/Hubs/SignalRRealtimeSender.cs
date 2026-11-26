using Messenger.Application.Messaging;
using Microsoft.AspNetCore.SignalR;

namespace Messenger.Api.Hubs;

/// <summary>Sendet Ereignisse über SignalR an alle Verbindungen der genannten Nutzer.</summary>
public sealed class SignalRRealtimeSender(IHubContext<ChatHub> hub) : IRealtimeSender
{
    public Task SendAsync(IReadOnlyCollection<Guid> userIds, string method, object payload, CancellationToken ct) =>
        userIds.Count == 0
            ? Task.CompletedTask
            : hub.Clients.Users(userIds.Select(UserIdProvider.Format).ToList()).SendAsync(method, payload, ct);
}

/// <summary>
/// Ordnet Verbindungen dem Nutzer aus dem Token zu (Claim „sub“). Die Schreibweise ist festgelegt, weil SignalR
/// Nutzer-IDs als Text vergleicht: Groß- und Kleinschreibung würden sonst über Zustellung oder Stille entscheiden.
/// </summary>
public sealed class UserIdProvider : IUserIdProvider
{
    public static string Format(Guid id) => id.ToString("D").ToLowerInvariant();

    public string? GetUserId(HubConnectionContext connection) =>
        Guid.TryParse(connection.User.FindFirst("sub")?.Value, out var id) ? Format(id) : null;
}
