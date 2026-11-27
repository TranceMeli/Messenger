using FluentValidation;
using Messenger.Application.Common;

namespace Messenger.Application.Messaging;

/// <param name="Body">Der Text der letzten Nachricht. Die Oberfläche kürzt ihn für die Vorschau. Bei gelöschten leer.</param>
/// <param name="Status">Nur bei eigenen Nachrichten (siehe <see cref="MessageDto.Status"/>).</param>
public sealed record LastMessageDto(
    long Seq,
    string Body,
    Guid SenderId,
    string SenderName,
    bool IsMine,
    bool SenderBlockedByMe,
    DateTime CreatedAt,
    string? Status,
    bool IsDeleted = false,
    bool DeletedByModeration = false,
    string? AttachmentKind = null);

/// <param name="Type">„Group“ oder „Direct“.</param>
/// <param name="Title">Gruppenname oder Name der anderen Person.</param>
/// <param name="Topic">Themenfarbe der Gruppe, bei privaten Unterhaltungen leer.</param>
/// <param name="UnreadCount">Ungelesene Nachrichten anderer. Nachrichten blockierter Personen zählen nicht.</param>
/// <param name="CanWrite">Bei <c>false</c> ist die Unterhaltung schreibgeschützt (nur privat).</param>
/// <param name="IsQuiet">Die Gruppe ist länger ruhig (Status <c>Inactive</c>).</param>
/// <param name="LastReadSeq">Bis wohin der Nutzer gelesen hat. Damit setzt die Oberfläche den „Neue Nachrichten“-Trenner.</param>
/// <param name="SharedGroupName">Nur privat: Name einer gemeinsamen aktiven Gruppe („Ihr kennt euch aus …“), sonst leer.</param>
/// <param name="CanDeleteForOthers">Der Nutzer darf in diesem Gruppenchat Nachrichten anderer löschen (Moderator, Admin). Das Recht gilt nur gegenüber niedrigeren Rollen, die Prüfung bleibt auf dem Server.</param>
/// <param name="IsArchived">Im Archiv des Nutzers. Archivierte stehen nicht in der Hauptliste und zählen nicht fürs Badge.</param>
/// <param name="PinnedAt">Angeheftet seit. Angeheftete stehen oben (höchstens drei).</param>
/// <param name="ActivityAt">Zeitpunkt der letzten Nachricht, sonst Beitritt bzw. Anlage. Danach wird sortiert.</param>
public sealed record ConversationSummaryDto(
    Guid Id,
    string Type,
    string Title,
    Guid? GroupId,
    Guid? OtherUserId,
    string? Topic,
    LastMessageDto? LastMessage,
    int UnreadCount,
    bool IsMuted,
    bool CanWrite,
    bool IsQuiet,
    DateTime ActivityAt,
    long LastReadSeq = 0,
    string? SharedGroupName = null,
    bool CanDeleteForOthers = false,
    bool IsArchived = false,
    DateTime? PinnedAt = null);

/// <param name="TotalUnread">Ungelesene Nachrichten in allen Unterhaltungen, ohne stummgeschaltete (für das Badge).</param>
public sealed record ConversationListDto(IReadOnlyList<ConversationSummaryDto> Conversations, int TotalUnread);

public sealed record ReceiptPersonDto(Guid UserId, string DisplayName);

/// <param name="ReadBy">Haben die Nachricht gelesen.</param>
/// <param name="DeliveredOnly">Haben sie erhalten, aber noch nicht gelesen.</param>
/// <param name="PendingCount">Noch nicht zugestellt. Namen werden bewusst nicht genannt.</param>
public sealed record MessageReceiptsDto(
    long Seq, IReadOnlyList<ReceiptPersonDto> ReadBy, IReadOnlyList<ReceiptPersonDto> DeliveredOnly, int PendingCount);

public sealed record MarkSeqRequest(long UpToSeq);

public sealed record StartDirectRequest(Guid UserId);
public sealed record SetConversationMutedRequest(bool Muted);
public sealed record SetConversationArchivedRequest(bool Archived);
public sealed record SetConversationPinnedRequest(bool Pinned);

public sealed class MarkSeqRequestValidator : AbstractValidator<MarkSeqRequest>
{
    public MarkSeqRequestValidator() =>
        RuleFor(x => x.UpToSeq).GreaterThanOrEqualTo(0).WithMessage("Die Nummer darf nicht negativ sein.");
}

/// <summary>Chat-Liste, Lese- und Zustellstatus und Stummschaltung.</summary>
public interface IChatService
{
    /// <summary>
    /// Alle Unterhaltungen des Nutzers, die zuletzt aktive zuerst. Legt fehlende Gruppenchats an. Der Abruf gilt als
    /// Zustellung der jeweils neuesten Nachricht.
    /// </summary>
    Task<ConversationListDto> ListAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Öffnet die private Unterhaltung mit einer Person oder legt sie an. Nur möglich, wenn beide gerade eine aktive
    /// Gruppe teilen und niemand blockiert hat. In allen anderen Fällen <c>NotFound</c>, mit derselben Meldung, damit
    /// weder die Existenz einer Person noch eine Blockade erkennbar wird. Eine bereits vorhandene Unterhaltung lässt
    /// sich immer öffnen (der Verlauf gehört beiden), auch wenn sie inzwischen schreibgeschützt ist.
    /// </summary>
    Task<Result<Guid>> StartDirectAsync(Guid userId, Guid otherUserId, CancellationToken ct);

    /// <summary>Markiert alles bis <paramref name="upToSeq"/> als gelesen (und damit zugestellt). Der Zeiger wandert nur vorwärts.</summary>
    Task<Result> MarkReadAsync(Guid userId, Guid conversationId, long upToSeq, CancellationToken ct);

    /// <summary>Markiert alles bis <paramref name="upToSeq"/> als zugestellt. Der Zeiger wandert nur vorwärts.</summary>
    Task<Result> MarkDeliveredAsync(Guid userId, Guid conversationId, long upToSeq, CancellationToken ct);

    /// <summary>Wer eine eigene Nachricht gelesen oder erhalten hat. Nur für den Absender, sonst <c>NotFound</c>.</summary>
    Task<Result<MessageReceiptsDto>> GetReceiptsAsync(Guid userId, Guid conversationId, long seq, CancellationToken ct);

    /// <summary>Schaltet die Unterhaltung stumm oder laut. Bei Gruppenchats ist das die Stummschaltung der Gruppe.</summary>
    Task<Result> SetMutedAsync(Guid userId, Guid conversationId, bool muted, CancellationToken ct);

    /// <summary>
    /// Legt die Unterhaltung ins Archiv oder holt sie zurück. Gilt nur für diesen Nutzer. Archivieren löst eine Anheftung.
    /// Wiederholen ist wirkungslos.
    /// </summary>
    Task<Result> SetArchivedAsync(Guid userId, Guid conversationId, bool archived, CancellationToken ct);

    /// <summary>
    /// Heftet die Unterhaltung oben an oder löst sie. Höchstens drei zugleich (409). Eine archivierte Unterhaltung kommt
    /// dabei aus dem Archiv zurück. Wiederholen ist wirkungslos.
    /// </summary>
    Task<Result> SetPinnedAsync(Guid userId, Guid conversationId, bool pinned, CancellationToken ct);
}
