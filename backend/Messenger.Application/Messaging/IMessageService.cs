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
    int? RecipientCount = null);

/// <param name="Messages">Aufsteigend nach <c>Seq</c>.</param>
/// <param name="HasMore">Es gibt weitere Nachrichten in der abgefragten Richtung (älter bei <c>before</c>, neuer bei <c>afterSeq</c>).</param>
/// <param name="LastSeq">Nummer der neuesten Nachricht der Unterhaltung. Damit weiß der Client, wie weit er ist.</param>
public sealed record MessagePageDto(IReadOnlyList<MessageDto> Messages, bool HasMore, long LastSeq);

/// <param name="ClientMessageId">Vom Client vergeben. Dieselbe ID erzeugt nie eine zweite Nachricht.</param>
public sealed record SendMessageRequest(Guid ClientMessageId, string Body);

/// <param name="Created"><c>false</c>, wenn dieselbe <c>ClientMessageId</c> schon gespeichert war (Wiederholung).</param>
public sealed record SendMessageResult(MessageDto Message, bool Created);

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
    Task<Result<SendMessageResult>> SendAsync(Guid userId, Guid conversationId, Guid clientMessageId, string body, CancellationToken ct);

    /// <summary>
    /// Verlauf blättern. Ohne <paramref name="before"/> und <paramref name="afterSeq"/> kommen die neuesten Nachrichten,
    /// mit <paramref name="before"/> die davor, mit <paramref name="afterSeq"/> die danach (Nachladen nach einer Pause).
    /// Gruppenchats zeigen nur Nachrichten ab dem Beitritt des Anfragenden.
    /// </summary>
    Task<Result<MessagePageDto>> GetHistoryAsync(
        Guid userId, Guid conversationId, long? before, long? afterSeq, int limit, CancellationToken ct);

    /// <summary>Die Unterhaltung der Gruppe, für Mitglieder. Legt sie bei älteren Gruppen beim ersten Zugriff an.</summary>
    Task<Result<Guid>> GetGroupConversationAsync(Guid userId, Guid groupId, CancellationToken ct);
}
