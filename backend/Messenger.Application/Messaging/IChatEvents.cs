using Messenger.Application.Common;
using Messenger.Domain.Messaging;

namespace Messenger.Application.Messaging;

// --- Ereignisse an die Clients. Sie sind bewusst neutral (für alle Empfänger gleich): Persönliche Angaben wie
// „von mir“ oder „blockiert“ leitet der Client selbst ab. Maßgeblich bleibt immer die REST-Schnittstelle. -------------

/// <summary>Neue Nachricht. Geht an alle, die die Unterhaltung gerade lesen dürfen, auch an die anderen Geräte des Absenders.</summary>
public sealed record MessageCreatedEvent(
    Guid ConversationId, Guid MessageId, long Seq, Guid SenderId, string SenderName, string Body, DateTime CreatedAt);

/// <summary>
/// Ein Empfänger hat weitergelesen oder Nachrichten erhalten. Geht nur an die Absender der betroffenen Nachrichten,
/// nicht an die ganze Gruppe: Wer wann gelesen hat, sieht nur, wer geschrieben hat.
/// </summary>
public sealed record StatusChangedEvent(Guid ConversationId, Guid ReaderId, long DeliveredSeq, long ReadSeq);

public sealed record TypingEvent(Guid ConversationId, Guid UserId, string DisplayName);

/// <param name="Reason">
/// „Joined“ (du bist einer Gruppe beigetreten), „Revoked“ (du hast keinen Zugriff mehr: Austritt oder Entfernung),
/// „MembersChanged“ (die Mitglieder deiner Gruppe haben sich geändert), „WritingChanged“ (eine private Unterhaltung ist
/// jetzt anders beschreibbar). Der Client lädt dann die Chat-Liste neu.
/// </param>
public sealed record ConversationChangedEvent(Guid? ConversationId, Guid? GroupId, string Reason);

/// <summary>Wie sich die Zeiger eines Nutzers durch einen Aufruf verändert haben.</summary>
public sealed record PointerChange(long OldDelivered, long NewDelivered, long OldRead, long NewRead)
{
    public bool Changed => NewDelivered > OldDelivered || NewRead > OldRead;
}

/// <summary>Der Transportweg zu den Clients, derzeit SignalR. Adressiert wird über Nutzer, nicht über Verbindungen.</summary>
public interface IRealtimeSender
{
    Task SendAsync(IReadOnlyCollection<Guid> userIds, string method, object payload, CancellationToken ct);
}

/// <summary>
/// Entscheidet, wer welches Ereignis bekommt, und sendet es. Die Zielgruppe wird bei jedem Ereignis neu aus der
/// Datenbank bestimmt (aktive Mitglieder, Blockaden). Dadurch verliert jemand den Empfang im selben Moment, in dem er
/// den Zugriff verliert, und es gibt keine veraltete Teilnehmerliste.
/// </summary>
public interface IChatEvents
{
    Task MessageCreatedAsync(Guid conversationId, Message message, CancellationToken ct);

    Task PointersChangedAsync(Guid readerId, Guid conversationId, PointerChange change, CancellationToken ct);

    /// <summary>Jemand hat die Gruppe verlassen oder wurde entfernt. Er bekommt „Revoked“, die anderen „MembersChanged“.</summary>
    Task GroupMemberLeftAsync(Guid groupId, Guid userId, CancellationToken ct);

    /// <summary>Jemand ist der Gruppe beigetreten. Er bekommt „Joined“, die anderen „MembersChanged“.</summary>
    Task GroupMemberJoinedAsync(Guid groupId, Guid userId, CancellationToken ct);

    /// <summary>Eine Blockade wurde gesetzt oder aufgehoben. Nur die blockierende Person erfährt davon („WritingChanged“).</summary>
    Task BlockChangedAsync(Guid blockerId, Guid blockedUserId, CancellationToken ct);

    /// <summary>
    /// Der Nutzer tippt. Nur wer schreiben darf, wird weitergemeldet, höchstens alle paar Sekunden, nicht an sich selbst
    /// und nicht an Personen, die ihn blockiert haben. Liefert <c>false</c>, wenn nichts gesendet wurde.
    /// </summary>
    Task<bool> TypingAsync(Guid userId, Guid conversationId, CancellationToken ct);
}
