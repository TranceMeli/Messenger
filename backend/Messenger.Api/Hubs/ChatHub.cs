using Messenger.Application.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Messenger.Api.Hubs;

/// <summary>
/// Echtzeit für den Chat. Der Hub verteilt nur Ereignisse (neue Nachricht, Status, Tippen, geänderte Mitgliedschaft).
/// Gespeichert und abgefragt wird über REST. Empfänger werden über den Nutzer adressiert, und bei jedem Ereignis neu
/// aus der Datenbank bestimmt. Ein Client kann sich also keiner Unterhaltung „anschließen“.
/// </summary>
[Authorize]
public sealed class ChatHub(IChatEvents events, IChatService chats) : Hub
{
    /// <summary>
    /// Der Nutzer tippt in der Unterhaltung. Wird nur weitergegeben, wenn er dort schreiben darf, und höchstens alle
    /// paar Sekunden. Die Antwort sagt, ob etwas gesendet wurde. Fehlerdetails gibt es bewusst keine.
    /// </summary>
    public Task<bool> Typing(Guid conversationId) =>
        events.TypingAsync(UserId, conversationId, Context.ConnectionAborted);

    /// <summary>Der Client hat Nachrichten bis <paramref name="upToSeq"/> erhalten. Die Antwort sagt, ob es gespeichert wurde.</summary>
    public async Task<bool> MarkDelivered(Guid conversationId, long upToSeq)
    {
        if (upToSeq < 0)
        {
            return false;
        }

        var result = await chats.MarkDeliveredAsync(UserId, conversationId, upToSeq, Context.ConnectionAborted);
        return result.IsSuccess;
    }

    private Guid UserId => Guid.Parse(Context.User?.FindFirst("sub")?.Value ?? throw new HubException("Nicht angemeldet."));
}
