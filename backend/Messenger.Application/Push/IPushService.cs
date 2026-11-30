using Messenger.Application.Common;

namespace Messenger.Application.Push;

/// <param name="Enabled">Der Server hat Schlüssel für Web Push. Ohne sie gibt es keine Mitteilungen.</param>
/// <param name="PublicKey">Der öffentliche VAPID-Schlüssel (base64url), mit dem der Browser sein Abonnement anlegt.</param>
public sealed record PushConfigDto(bool Enabled, string? PublicKey);

public sealed record PushKeys(string P256dh, string Auth);

/// <summary>Das Abonnement, wie der Browser es liefert (<c>PushSubscription.toJSON()</c>).</summary>
public sealed record SubscribePushRequest(string Endpoint, PushKeys Keys);

public sealed record UnsubscribePushRequest(string Endpoint);

public interface IPushService
{
    PushConfigDto GetConfig();

    /// <summary>
    /// Legt das Abonnement für das aktuelle Gerät an oder ersetzt es. Ein Browser hat genau eines: Meldet sich ein anderer
    /// Nutzer im selben Browser an, geht es auf ihn über. Gleiche Anfragen ändern nichts.
    /// </summary>
    Task<Result> SubscribeAsync(Guid userId, Guid deviceId, SubscribePushRequest request, CancellationToken ct);

    /// <summary>Löscht das Abonnement. Wer keines hat, bekommt trotzdem Erfolg.</summary>
    Task<Result> UnsubscribeAsync(Guid userId, string endpoint, CancellationToken ct);

    /// <summary>Schickt eine Testmitteilung an das aktuelle Gerät, damit man sieht, dass alles ankommt.</summary>
    Task<Result> SendTestAsync(Guid userId, Guid deviceId, CancellationToken ct);
}

/// <summary>Was ein Push-Dienst zurückmeldet.</summary>
public enum PushOutcome
{
    Delivered,

    /// <summary>Das Abonnement gibt es nicht mehr (404 oder 410). Es wird gelöscht.</summary>
    Gone,

    /// <summary>Vorübergehend nicht zustellbar. Das Abonnement bleibt.</summary>
    Failed,
}

public sealed record PushTarget(string Endpoint, string P256dh, string Auth);

/// <summary>
/// Der Inhalt einer Mitteilung. <b>Nie der Nachrichtentext</b>: Er enthält nur, worum es geht (Chat, Absender) und wohin
/// ein Klick führt. Den Satz dazu setzt der Service Worker zusammen.
/// </summary>
/// <param name="Lang">Sprache der Mitteilung („de“ oder „en“). Der Service Worker setzt den festen Satz dazu in dieser Sprache.</param>
public sealed record PushPayload(string Kind, string Title, Guid? ConversationId, string Lang = "de");

/// <summary>Verschickt eine Mitteilung an einen Browser. Austauschbar, damit Tests nichts ins Netz senden.</summary>
public interface IPushSender
{
    Task<PushOutcome> SendAsync(PushTarget target, PushPayload payload, CancellationToken ct);
}

/// <summary>Eine neue Nachricht, für die Mitteilungen vorbereitet werden. Die Zustellung läuft im Hintergrund.</summary>
public sealed record PushJob(Guid ConversationId, Guid MessageId, Guid SenderId);

public interface IPushQueue
{
    /// <summary>Stellt den Auftrag in die Warteschlange. Gibt sofort zurück und wirft nie: Push darf das Senden nie stören.</summary>
    void Enqueue(PushJob job);
}
