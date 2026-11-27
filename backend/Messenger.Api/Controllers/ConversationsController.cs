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
    /// <summary>Obergrenze für eine Upload-Anfrage in Byte: 10 MB Datei plus Platz für Formularfelder.</summary>
    private const int MaxRequestBytes = 11 * 1024 * 1024;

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

    /// <summary>Legt die Unterhaltung ins Archiv oder holt sie zurück. Gilt nur für den Nutzer.</summary>
    [HttpPut("conversations/{conversationId:guid}/archive")]
    public async Task<IActionResult> Archive(Guid conversationId, SetConversationArchivedRequest request, CancellationToken ct)
    {
        var result = await chats.SetArchivedAsync(this.GetUserId(), conversationId, request.Archived, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>Heftet die Unterhaltung oben an oder löst sie. Höchstens drei, sonst 409.</summary>
    [HttpPut("conversations/{conversationId:guid}/pin")]
    public async Task<IActionResult> Pin(Guid conversationId, SetConversationPinnedRequest request, CancellationToken ct)
    {
        var result = await chats.SetPinnedAsync(this.GetUserId(), conversationId, request.Pinned, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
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
    /// Sendet eine Nachricht mit einer Datei (Formular: <c>file</c>, <c>clientMessageId</c>, optional <c>caption</c> und
    /// <c>replyToMessageId</c>). Der Typ wird aus dem Inhalt erkannt, nicht aus der Endung. 201 beim Speichern, 200 bei
    /// einer Wiederholung derselben <c>clientMessageId</c>. Begrenzt pro Nutzer wie das Senden.
    /// </summary>
    [HttpPost("conversations/{conversationId:guid}/attachments")]
    [EnableRateLimiting("messages")]
    // Etwas über der Dateigrenze von 10 MB (Media:MaxBytes), damit Formularfelder Platz haben. Die genaue Grenze prüft der Dienst
    // und antwortet verständlich. Diese hier schützt nur davor, riesige Anfragen überhaupt zu lesen.
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<IActionResult> Upload(Guid conversationId, [FromForm] UploadAttachmentForm form, CancellationToken ct)
    {
        if (form.File is null || form.File.Length == 0)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["file"] = ["Bitte wähle eine Datei."] }));
        }

        if (form.ClientMessageId == Guid.Empty)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["clientMessageId"] = ["Die Nachricht braucht eine ID."] }));
        }

        await using var content = form.File.OpenReadStream();
        var result = await messages.SendAttachmentAsync(
            this.GetUserId(), conversationId, form.ClientMessageId, form.Caption, form.ReplyToMessageId,
            new UploadedFile(content, form.File.FileName), ct);
        if (!result.IsSuccess)
        {
            return result.Error!.ToActionResult();
        }

        return result.Value.Created
            ? Created($"/api/conversations/{conversationId}/messages?afterSeq={result.Value.Message.Seq - 1}", result.Value.Message)
            : Ok(result.Value.Message);
    }

    /// <summary>
    /// Die Datei einer Nachricht oder mit <c>?thumbnail=true</c> ihr Vorschaubild. Nur für Mitglieder der Unterhaltung,
    /// sonst 404. Bilder zeigt der Browser an, alles andere lädt er herunter. Die Antwort sagt dem Browser, die Datei nie
    /// als etwas anderes zu deuten und keine Skripte auszuführen.
    /// </summary>
    [HttpGet("conversations/{conversationId:guid}/messages/{seq:long}/attachment")]
    public async Task<IActionResult> Attachment(Guid conversationId, long seq, [FromQuery] bool thumbnail = false, CancellationToken ct = default)
    {
        var result = await messages.GetAttachmentAsync(this.GetUserId(), conversationId, seq, thumbnail, ct);
        if (!result.IsSuccess)
        {
            return result.Error!.ToActionResult();
        }

        var file = result.Value;
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        // Nur für die eigene Sitzung zwischenspeichern: Ein gemeinsamer Cache dürfte die Datei sonst an Dritte ausliefern.
        Response.Headers.CacheControl = "private, max-age=3600";
        if (file.Inline)
        {
            Response.Headers.ContentDisposition = new System.Net.Mime.ContentDisposition { Inline = true, FileName = file.FileName }.ToString();
            return File(file.Content, file.ContentType);
        }

        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>Ändert eine eigene Nachricht, solange das Bearbeitungsfenster offen ist. Begrenzt pro Nutzer wie das Senden.</summary>
    [HttpPut("conversations/{conversationId:guid}/messages/{seq:long}")]
    [EnableRateLimiting("messages")]
    public async Task<IActionResult> Edit(Guid conversationId, long seq, EditMessageRequest request, CancellationToken ct)
    {
        var result = await messages.EditAsync(this.GetUserId(), conversationId, seq, request.Body, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Setzt oder entfernt eine Reaktion (feste Auswahl). Wiederholen ist wirkungslos. Antwort: die Zähler der Nachricht.</summary>
    [HttpPut("conversations/{conversationId:guid}/messages/{seq:long}/reaction")]
    [EnableRateLimiting("messages")]
    public async Task<IActionResult> SetReaction(Guid conversationId, long seq, SetReactionRequest request, CancellationToken ct)
    {
        var result = await messages.SetReactionAsync(this.GetUserId(), conversationId, seq, request.Emoji, request.Active, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Wer wie reagiert hat. Personen, die der Anfragende blockiert hat, fehlen.</summary>
    [HttpGet("conversations/{conversationId:guid}/messages/{seq:long}/reactions")]
    public async Task<IActionResult> Reactions(Guid conversationId, long seq, CancellationToken ct)
    {
        var result = await messages.GetReactionsAsync(this.GetUserId(), conversationId, seq, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Löscht eine Nachricht für alle (eigene, oder als Moderator die einer niedrigeren Rolle). Wiederholen ist wirkungslos.</summary>
    [HttpDelete("conversations/{conversationId:guid}/messages/{seq:long}")]
    [EnableRateLimiting("messages")]
    public async Task<IActionResult> Delete(Guid conversationId, long seq, CancellationToken ct)
    {
        var result = await messages.DeleteAsync(this.GetUserId(), conversationId, seq, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    /// <summary>
    /// Sendet eine Nachricht. 201 beim Speichern, 200 bei einer Wiederholung derselben <c>clientMessageId</c>
    /// (dann kommt die bereits gespeicherte Nachricht zurück). Begrenzt pro Nutzer.
    /// </summary>
    [HttpPost("conversations/{conversationId:guid}/messages")]
    [EnableRateLimiting("messages")]
    public async Task<IActionResult> Send(Guid conversationId, SendMessageRequest request, CancellationToken ct)
    {
        var result = await messages.SendAsync(this.GetUserId(), conversationId, request.ClientMessageId, request.Body, request.ReplyToMessageId, ct);
        if (!result.IsSuccess)
        {
            return result.Error!.ToActionResult();
        }

        return result.Value.Created
            ? Created($"/api/conversations/{conversationId}/messages?afterSeq={result.Value.Message.Seq - 1}", result.Value.Message)
            : Ok(result.Value.Message);
    }
}

/// <summary>Das Formular für eine Nachricht mit Datei.</summary>
public sealed class UploadAttachmentForm
{
    public Guid ClientMessageId { get; set; }

    public string? Caption { get; set; }

    public Guid? ReplyToMessageId { get; set; }

    public IFormFile? File { get; set; }
}
