using FluentValidation;
using Messenger.Application.Common;
using Messenger.Domain.Messaging;

namespace Messenger.Application.Messaging;

/// <param name="Seq">Fortlaufende Nummer in der Unterhaltung. Clients laden damit gezielt nach.</param>
/// <param name="SenderBlockedByMe">
/// Der Absender steht auf der Blockliste des Anfragenden. Die Oberfläche klappt die Nachricht dann ein.
/// Der Text wird trotzdem geliefert, damit „Anzeigen“ ohne weiteren Aufruf geht.
/// </param>
/// <param name="ClientMessageId">Nur für eigene Nachrichten gesetzt. Damit ordnet der Client seine vorläufige Nachricht zu.</param>
/// <param name="Status">
/// Nur bei eigenen Nachrichten: „Sent“ (gespeichert), „Delivered“ (bei allen Empfängern angekommen) oder „Read“
/// (von allen gelesen). Empfänger, die den Absender blockiert haben, zählen nicht mit.
/// </param>
/// <param name="ReadCount">Nur bei eigenen Nachrichten: wie viele Empfänger sie gelesen haben („Gelesen von n“).</param>
/// <param name="RecipientCount">Nur bei eigenen Nachrichten: wie viele Empfänger es gibt.</param>
/// <param name="EditedAt">Wann der Absender den Text zuletzt geändert hat. <c>null</c>, wenn nie.</param>
/// <param name="IsDeleted">Für alle gelöscht. <c>Body</c> ist dann leer, die Oberfläche zeigt einen Platzhalter.</param>
/// <param name="DeletedByModeration">Gelöscht von der Moderation statt vom Absender. Der Platzhalter sagt es dann offen.</param>
/// <param name="ReplyTo">Die Nachricht, auf die diese antwortet, als Zitat. <c>null</c>, wenn es keine Antwort ist.</param>
/// <param name="Reactions">Zähler je Emoji in fester Reihenfolge. Reaktionen blockierter Personen zählen für den Anfragenden nicht.</param>
public sealed record MessageDto(
    Guid Id,
    Guid ConversationId,
    long Seq,
    Guid SenderId,
    string SenderName,
    string Body,
    DateTime CreatedAt,
    bool IsMine,
    bool SenderBlockedByMe,
    Guid? ClientMessageId,
    string? Status = null,
    int? ReadCount = null,
    int? RecipientCount = null,
    DateTime? EditedAt = null,
    bool IsDeleted = false,
    bool DeletedByModeration = false,
    ReplyPreviewDto? ReplyTo = null,
    IReadOnlyList<ReactionDto>? Reactions = null,
    AttachmentDto? Attachment = null);

/// <param name="Kind">„Image“ (mit Vorschau) oder „File“ (zum Herunterladen).</param>
/// <param name="HasThumbnail">Bei Bildern immer wahr. Die Vorschau lädt der Client mit <c>?thumbnail=true</c>.</param>
public sealed record AttachmentDto(
    string FileName, string ContentType, string Kind, long SizeBytes, int? Width, int? Height, bool HasThumbnail);

/// <summary>Eine hochgeladene Datei, noch ungeprüft.</summary>
public sealed record UploadedFile(Stream Content, string FileName);

/// <param name="Inline">Bilder zeigt der Browser an, alles andere lädt er herunter.</param>
public sealed record AttachmentFile(Stream Content, string ContentType, string FileName, bool Inline);

/// <summary>Ein Zitat. Der Text wird gekürzt und fehlt, wenn der Anfragende die Originalnachricht nicht sehen darf.</summary>
/// <param name="Unavailable">
/// Das Original liegt vor dem Beitritt des Anfragenden oder ist nicht auffindbar. Name und Text bleiben dann leer,
/// damit ein Zitat keinen Verlauf verrät, den man nicht sehen darf.
/// </param>
/// <param name="SenderBlockedByMe">Der Absender des Originals steht auf der Blockliste des Anfragenden. Text bleibt leer.</param>
public sealed record ReplyPreviewDto(
    Guid MessageId,
    long Seq,
    Guid SenderId,
    string SenderName,
    string Text,
    bool IsDeleted,
    bool Unavailable,
    bool SenderBlockedByMe);

/// <param name="Count">Wie viele Personen so reagiert haben, ohne Blockierte.</param>
/// <param name="Mine">Ich habe so reagiert.</param>
public sealed record ReactionDto(string Emoji, int Count, bool Mine);

public sealed record ReactionPersonDto(Guid UserId, string DisplayName);

public sealed record ReactionDetailDto(string Emoji, IReadOnlyList<ReactionPersonDto> People);

public sealed record SetReactionRequest(string Emoji, bool Active);

public sealed class SetReactionRequestValidator : AbstractValidator<SetReactionRequest>
{
    public SetReactionRequestValidator()
    {
        RuleFor(x => x.Emoji)
            .Must(Reactions.IsAllowed).WithMessage("Diese Reaktion gibt es nicht.");
    }
}

/// <param name="Messages">Aufsteigend nach <c>Seq</c>.</param>
/// <param name="HasMore">Es gibt weitere Nachrichten in der abgefragten Richtung (älter bei <c>before</c>, neuer bei <c>afterSeq</c>).</param>
/// <param name="LastSeq">Nummer der neuesten Nachricht der Unterhaltung. Damit weiß der Client, wie weit er ist.</param>
public sealed record MessagePageDto(IReadOnlyList<MessageDto> Messages, bool HasMore, long LastSeq);

/// <param name="ClientMessageId">Vom Client vergeben. Dieselbe ID erzeugt nie eine zweite Nachricht.</param>
/// <param name="ReplyToMessageId">Optional: die Nachricht, auf die geantwortet wird. Sie muss in derselben Unterhaltung liegen.</param>
public sealed record SendMessageRequest(Guid ClientMessageId, string Body, Guid? ReplyToMessageId = null);

/// <param name="Created"><c>false</c>, wenn dieselbe <c>ClientMessageId</c> schon gespeichert war (Wiederholung).</param>
public sealed record SendMessageResult(MessageDto Message, bool Created);

public sealed record EditMessageRequest(string Body);

public sealed class EditMessageRequestValidator : AbstractValidator<EditMessageRequest>
{
    public EditMessageRequestValidator()
    {
        RuleFor(x => x.Body)
            .NotNull().WithMessage("Bitte schreibe eine Nachricht.")
            .Must(b => b is null || b.Trim().Length > 0).WithMessage("Bitte schreibe eine Nachricht.")
            .Must(b => b is null || b.Trim().Length <= Message.BodyMaxLength)
            .WithMessage($"Die Nachricht darf höchstens {Message.BodyMaxLength} Zeichen lang sein.");
    }
}

public sealed class SendMessageRequestValidator : AbstractValidator<SendMessageRequest>
{
    public SendMessageRequestValidator()
    {
        RuleFor(x => x.ClientMessageId).NotEmpty().WithMessage("Die Nachricht braucht eine ID.");
        RuleFor(x => x.Body)
            .NotNull().WithMessage("Bitte schreibe eine Nachricht.")
            .Must(b => b is null || b.Trim().Length > 0).WithMessage("Bitte schreibe eine Nachricht.")
            .Must(b => b is null || b.Trim().Length <= Message.BodyMaxLength)
            .WithMessage($"Die Nachricht darf höchstens {Message.BodyMaxLength} Zeichen lang sein.");
    }
}

public interface IMessageService
{
    Task<Result<SendMessageResult>> SendAsync(
        Guid userId, Guid conversationId, Guid clientMessageId, string body, Guid? replyToMessageId, CancellationToken ct);

    /// <summary>
    /// Sendet eine Nachricht mit einer Datei und optionalem Text. Die Datei wird geprüft (Typ aus dem Inhalt, Größe,
    /// bei Bildern Abmessungen), bereinigt und gespeichert, Nachricht und Anhang entstehen gemeinsam.
    /// </summary>
    Task<Result<SendMessageResult>> SendAttachmentAsync(
        Guid userId, Guid conversationId, Guid clientMessageId, string? caption, Guid? replyToMessageId, UploadedFile file, CancellationToken ct);

    /// <summary>Die Datei einer Nachricht (oder ihr Vorschaubild) für alle, die die Nachricht sehen dürfen.</summary>
    Task<Result<AttachmentFile>> GetAttachmentAsync(Guid userId, Guid conversationId, long seq, bool thumbnail, CancellationToken ct);

    /// <summary>
    /// Setzt oder entfernt eine Reaktion. Wiederholen ist wirkungslos. Gibt die Zähler der Nachricht zurück.
    /// Verlangt Schreibzugriff und eine ungelöschte, sichtbare Nachricht.
    /// </summary>
    Task<Result<IReadOnlyList<ReactionDto>>> SetReactionAsync(
        Guid userId, Guid conversationId, long seq, string emoji, bool active, CancellationToken ct);

    /// <summary>Wer wie reagiert hat („Wer hat reagiert?“), ohne Personen, die der Anfragende blockiert hat.</summary>
    Task<Result<IReadOnlyList<ReactionDetailDto>>> GetReactionsAsync(Guid userId, Guid conversationId, long seq, CancellationToken ct);

    /// <summary>
    /// Verlauf blättern. Ohne <paramref name="before"/> und <paramref name="afterSeq"/> kommen die neuesten Nachrichten,
    /// mit <paramref name="before"/> die davor, mit <paramref name="afterSeq"/> die danach (Nachladen nach einer Pause).
    /// Gruppenchats zeigen nur Nachrichten ab dem Beitritt des Anfragenden.
    /// </summary>
    Task<Result<MessagePageDto>> GetHistoryAsync(
        Guid userId, Guid conversationId, long? before, long? afterSeq, int limit, CancellationToken ct);

    /// <summary>
    /// Ändert den Text einer eigenen Nachricht, solange das Bearbeitungsfenster offen ist (Standard 15 Minuten).
    /// 404 für Unbekanntes, 403 bei fremden Nachrichten, 409 bei gelöschten oder zu alten.
    /// </summary>
    Task<Result<MessageDto>> EditAsync(Guid userId, Guid conversationId, long seq, string body, CancellationToken ct);

    /// <summary>
    /// Löscht eine Nachricht für alle. Der Absender darf das jederzeit, in Gruppen auch Moderatoren und Admins gegenüber
    /// niedrigeren Rollen. Wiederholtes Löschen ist wirkungslos (kein Fehler).
    /// </summary>
    Task<Result> DeleteAsync(Guid userId, Guid conversationId, long seq, CancellationToken ct);

    /// <summary>Die Unterhaltung der Gruppe, für Mitglieder. Legt sie bei älteren Gruppen beim ersten Zugriff an.</summary>
    Task<Result<Guid>> GetGroupConversationAsync(Guid userId, Guid groupId, CancellationToken ct);
}
