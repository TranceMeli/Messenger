using Messenger.Api.Infrastructure;
using Messenger.Application.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Messenger.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class ConversationsController(IMessageService messages, IChatService chats) : ControllerBase
{
    /// <summary>Chat-Liste mit letzter Nachricht und Ungelesen-Zähler. Legt fehlende Gruppenchats an.</summary>
    [HttpGet("conversations")]
    public async Task<ConversationListDto> List(CancellationToken ct) => await chats.ListAsync(this.GetUserId(), ct);

    /// <summary>
    /// Öffnet die private Unterhaltung mit einer Person oder legt sie an. Nur mit Personen aus einer gemeinsamen aktiven
    /// Gruppe und ohne Blockade, sonst 404 (immer dieselbe Antwort, egal warum).
    /// </summary>
    [HttpPost("conversations/direct")]
    public async Task<IActionResult> StartDirect(StartDirectRequest request, CancellationToken ct)
    {
        var result = await chats.StartDirectAsync(this.GetUserId(), request.UserId, ct);
        return result.IsSuccess ? Ok(new { conversationId = result.Value }) : result.Error!.ToActionResult();
    }

    /// <summary>Alles bis <c>upToSeq</c> gelesen (und damit zugestellt). Der Zeiger wandert nur vorwärts.</summary>
    [HttpPost("conversations/{conversationId:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid conversationId, MarkSeqRequest request, CancellationToken ct)
    {
        var result = await chats.MarkReadAsync(this.GetUserId(), conversationId, request.UpToSeq, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Alles bis <c>upToSeq</c> zugestellt. Der Zeiger wandert nur vorwärts.</summary>
    [HttpPost("conversations/{conversationId:guid}/delivered")]
    public async Task<IActionResult> MarkDelivered(Guid conversationId, MarkSeqRequest request, CancellationToken ct)
    {
        var result = await chats.MarkDeliveredAsync(this.GetUserId(), conversationId, request.UpToSeq, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Wer eine eigene Nachricht gelesen oder erhalten hat. Nur für den Absender, sonst 404.</summary>
    [HttpGet("conversations/{conversationId:guid}/messages/{seq:long}/receipts")]
    public async Task<IActionResult> Receipts(Guid conversationId, long seq, CancellationToken ct)
    {
        var result = await chats.GetReceiptsAsync(this.GetUserId(), conversationId, seq, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("conversations/{conversationId:guid}/mute")]
    public async Task<IActionResult> Mute(Guid conversationId, SetConversationMutedRequest request, CancellationToken ct)
    {
        var result = await chats.SetMutedAsync(this.GetUserId(), conversationId, request.Muted, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>
    /// Die Unterhaltung einer Gruppe. Ältere Gruppen bekommen sie hier beim ersten Aufruf. Für Nicht-Mitglieder 404.
    /// </summary>
    [HttpGet("groups/{groupId:guid}/conversation")]
    public async Task<IActionResult> GroupConversation(Guid groupId, CancellationToken ct)
    {
        var result = await messages.GetGroupConversationAsync(this.GetUserId(), groupId, ct);
        return result.IsSuccess ? Ok(new { conversationId = result.Value }) : result.Error!.ToActionResult();
    }

    /// <summary>
    /// Verlauf. Ohne Angabe die neuesten Nachrichten, mit <c>before</c> ältere (Blättern nach oben), mit <c>afterSeq</c>
    /// neuere (Nachladen nach einer Pause). Beides zugleich ist nicht möglich.
    /// </summary>
    [HttpGet("conversations/{conversationId:guid}/messages")]
    public async Task<IActionResult> History(
        Guid conversationId, [FromQuery] long? before, [FromQuery] long? afterSeq, [FromQuery] int limit = 0, CancellationToken ct = default)
    {
        if (before is not null && afterSeq is not null)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["before"] = ["„before“ und „afterSeq“ lassen sich nicht kombinieren."],
            }));
        }

        var result = await messages.GetHistoryAsync(this.GetUserId(), conversationId, before, afterSeq, limit, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>
    /// Sendet eine Nachricht. 201 beim Speichern, 200 bei einer Wiederholung derselben <c>clientMessageId</c>
    /// (dann kommt die bereits gespeicherte Nachricht zurück). Begrenzt pro Nutzer.
    /// </summary>
    [HttpPost("conversations/{conversationId:guid}/messages")]
    [EnableRateLimiting("messages")]
    public async Task<IActionResult> Send(Guid conversationId, SendMessageRequest request, CancellationToken ct)
    {
        var result = await messages.SendAsync(this.GetUserId(), conversationId, request.ClientMessageId, request.Body, ct);
        if (!result.IsSuccess)
        {
            return result.Error!.ToActionResult();
        }

        return result.Value.Created
            ? Created($"/api/conversations/{conversationId}/messages?afterSeq={result.Value.Message.Seq - 1}", result.Value.Message)
            : Ok(result.Value.Message);
    }
}
