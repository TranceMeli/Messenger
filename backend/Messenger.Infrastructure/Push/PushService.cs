using Messenger.Application.Common;
using Messenger.Application.Push;
using Messenger.Domain.Users;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Push;

public sealed class PushService(
    AppDbContext db, IOptions<PushOptions> options, IPushSender sender, TimeProvider time, IRequestLanguage language) : IPushService
{
    private PushOptions Options => options.Value;

    private static Result Fail(ErrorCode code, string message) => Result.Failure(new Error(code, message));

    public PushConfigDto GetConfig() => Options.Enabled ? new PushConfigDto(true, Options.PublicKey) : new PushConfigDto(false, null);

    public async Task<Result> SubscribeAsync(Guid userId, Guid deviceId, SubscribePushRequest request, CancellationToken ct)
    {
        if (!Options.Enabled)
        {
            return Fail(ErrorCode.Conflict, "Mitteilungen sind auf diesem Server nicht eingerichtet.");
        }

        if (!IsAllowedEndpoint(request.Endpoint, Options.AllowedHosts))
        {
            return Fail(ErrorCode.Validation, "Diese Adresse ist kein bekannter Push-Dienst.");
        }

        if (!IsKey(request.Keys.P256dh) || !IsKey(request.Keys.Auth))
        {
            return Fail(ErrorCode.Validation, "Die Schlüssel des Abonnements sind ungültig.");
        }

        // Das Gerät muss dem Nutzer gehören und aktiv sein: Ein widerrufenes Gerät bekommt keine Mitteilungen.
        var deviceActive = await db.Devices.AsNoTracking()
            .AnyAsync(d => d.Id == deviceId && d.UserId == userId && d.RevokedAt == null, ct);
        if (!deviceActive)
        {
            return Fail(ErrorCode.NotFound, "Gerät nicht gefunden.");
        }

        var now = time.GetUtcNow().UtcDateTime;
        // Ein Gerät hat ein Abonnement. Ein altes (etwa nach dem Erneuern im Browser) weicht dem neuen.
        await db.PushSubscriptions.Where(s => s.DeviceId == deviceId && s.Endpoint != request.Endpoint).ExecuteDeleteAsync(ct);

        var existing = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == request.Endpoint, ct);
        if (existing is null)
        {
            db.PushSubscriptions.Add(new PushSubscription
            {
                UserId = userId, DeviceId = deviceId, Endpoint = request.Endpoint,
                P256dh = request.Keys.P256dh, Auth = request.Keys.Auth, CreatedAt = now, UpdatedAt = now,
            });
        }
        else
        {
            // Dieselbe Adresse gehört dem Browser, nicht dem Nutzer: Wer sich dort neu anmeldet, übernimmt sie.
            existing.UserId = userId;
            existing.DeviceId = deviceId;
            existing.P256dh = request.Keys.P256dh;
            existing.Auth = request.Keys.Auth;
            existing.UpdatedAt = now;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Zwei gleiche Anfragen zugleich: Die zweite findet die Zeile der ersten, es ist nichts mehr zu tun.
            db.ChangeTracker.Clear();
        }

        return Result.Success();
    }

    public async Task<Result> UnsubscribeAsync(Guid userId, string endpoint, CancellationToken ct)
    {
        await db.PushSubscriptions.Where(s => s.UserId == userId && s.Endpoint == endpoint).ExecuteDeleteAsync(ct);
        return Result.Success();
    }

    public async Task<Result> SendTestAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        if (!Options.Enabled)
        {
            return Fail(ErrorCode.Conflict, "Mitteilungen sind auf diesem Server nicht eingerichtet.");
        }

        var subscription = await db.PushSubscriptions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId && s.DeviceId == deviceId, ct);
        if (subscription is null)
        {
            return Fail(ErrorCode.NotFound, "Auf diesem Gerät sind Mitteilungen nicht eingeschaltet.");
        }

        var outcome = await sender.SendAsync(
            new PushTarget(subscription.Endpoint, subscription.P256dh, subscription.Auth),
            new PushPayload(
                "test",
                language.Code == "en" ? "Notifications are on" : "Mitteilungen sind eingeschaltet",
                null,
                language.Code), ct);
        if (outcome == PushOutcome.Gone)
        {
            await db.PushSubscriptions.Where(s => s.Id == subscription.Id).ExecuteDeleteAsync(ct);
            return Fail(ErrorCode.NotFound, "Das Abonnement ist abgelaufen. Schalte Mitteilungen bitte neu ein.");
        }

        return outcome == PushOutcome.Delivered
            ? Result.Success()
            : Fail(ErrorCode.Conflict, "Der Push-Dienst hat die Testmitteilung nicht angenommen. Versuche es gleich noch einmal.");
    }

    /// <summary>Nur https-Adressen bei bekannten Push-Diensten (die Adresse selbst, nicht irgendein Teil davon).</summary>
    internal static bool IsAllowedEndpoint(string? endpoint, IEnumerable<string> allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > PushSubscription.EndpointMaxLength
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo) || uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        var host = uri.IdnHost.ToLowerInvariant();
        return allowedHosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal));
    }

    /// <summary>Ein Schlüssel ist base64url ohne Auffüllung und nicht leer.</summary>
    internal static bool IsKey(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= PushSubscription.KeyMaxLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
