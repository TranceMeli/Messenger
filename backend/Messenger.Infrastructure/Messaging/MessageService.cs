using System.Collections.Concurrent;
using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Media;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Media;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Messaging;

/// <summary>Einstellungen zu Nachrichten (Konfigurationsabschnitt „Messaging“).</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>So lange nach dem Senden darf der Absender den Text ändern. Löschen ist nicht begrenzt.</summary>
    public int EditWindowMinutes { get; set; } = 15;
}

public sealed class MessageService(
    AppDbContext db,
    IConversationAuthorizer conversations,
    IConversationProvisioner provisioner,
    IGroupAuthorizer groups,
    IChatEvents events,
    IMediaStorage storage,
    IMediaProcessor processor,
    IOptions<MessagingOptions> options,
    IRequestLanguage language,
    TimeProvider time) : IMessageService
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;

    // Pro Unterhaltung nacheinander senden. So vergibt eine Instanz die Nummern ohne Wettlauf. Bei mehreren Instanzen
    // fängt der eindeutige Index (ConversationId, Seq) den Wettlauf ab, und das Senden wiederholt sich.
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Locks = new();

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // --- Senden ------------------------------------------------------------------------------------------------

    public async Task<Result<SendMessageResult>> SendAsync(
        Guid userId, Guid conversationId, Guid clientMessageId, string body, Guid? replyToMessageId, CancellationToken ct)
    {
        var allowed = await conversations.RequireWriteAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        if (await ValidateReplyAsync(allowed.Value, replyToMessageId, ct) is { } replyError)
        {
            return replyError;
        }

        var text = body.Trim();
        var gate = Locks.GetOrAdd(conversationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                // Eine Wiederholung nach Verbindungsabbruch liefert die gespeicherte Nachricht, statt eine zweite anzulegen.
                if (await FindReplayAsync(userId, clientMessageId, ct) is { } replay)
                {
                    return replay.ConversationId == conversationId
                        ? new SendMessageResult(await ToDtoAsync(userId, allowed.Value, replay, ct), false)
                        : new Error(ErrorCode.Conflict, "Diese Nachrichten-ID wurde schon für eine andere Unterhaltung verwendet.");
                }

                var message = await TryStoreAsync(userId, allowed.Value, clientMessageId, text, replyToMessageId, null, ct);
                if (message is not null)
                {
                    // Erst nach dem Speichern melden: Ein Client, der das Ereignis bekommt, findet die Nachricht per REST.
                    await events.MessageCreatedAsync(conversationId, message, ct);
                    await UnarchiveForAsync(allowed.Value, message, ct);
                    return new SendMessageResult(await ToDtoAsync(userId, allowed.Value, message, ct), true);
                }
            }
        }
        finally
        {
            gate.Release();
        }

        return new Error(ErrorCode.Conflict, "Die Nachricht konnte gerade nicht gespeichert werden. Bitte versuche es erneut.");
    }

    /// <summary>
    /// Holt die Unterhaltung für alle zurück aus dem Archiv, für die eine neue Nachricht etwas bedeutet: für den Absender
    /// selbst (er schreibt dort) und für alle, die den Chat nicht stummgeschaltet haben und den Absender nicht blockiert
    /// haben. Stumme Chats bleiben im Archiv, das ist ihr Zweck. Betroffene Geräte laden ihre Liste neu.
    /// </summary>
    private async Task UnarchiveForAsync(ConversationAccess access, Message message, CancellationToken ct)
    {
        var archived = await db.ConversationMembers
            .Where(m => m.ConversationId == message.ConversationId && m.IsArchived)
            .ToListAsync(ct);
        if (archived.Count == 0)
        {
            return;
        }

        var userIds = archived.Select(m => m.UserId).ToList();
        // Stumm: bei Gruppen steht es an der Mitgliedschaft, bei privaten Chats an der persönlichen Zeile.
        var mutedInGroup = access.GroupId is { } groupId
            ? await db.GroupMembers.AsNoTracking()
                .Where(g => g.GroupId == groupId && g.IsMuted && userIds.Contains(g.UserId))
                .Select(g => g.UserId).ToListAsync(ct)
            : [];
        var blockers = await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockedUserId == message.SenderId && userIds.Contains(b.BlockerId))
            .Select(b => b.BlockerId).ToListAsync(ct);

        var restored = new List<Guid>();
        foreach (var member in archived)
        {
            var ownMessage = member.UserId == message.SenderId;
            var muted = access.GroupId is not null ? mutedInGroup.Contains(member.UserId) : member.IsMuted;
            if (ownMessage || (!muted && !blockers.Contains(member.UserId)))
            {
                member.IsArchived = false;
                restored.Add(member.UserId);
            }
        }

        if (restored.Count == 0)
        {
            return;
        }

        await db.SaveChangesAsync(ct);
        await events.ListChangedAsync(restored, message.ConversationId, ct);
    }

    /// <summary>Eine Antwort braucht ein sichtbares, ungelöschtes Original in derselben Unterhaltung.</summary>
    private async Task<Error?> ValidateReplyAsync(ConversationAccess access, Guid? replyToMessageId, CancellationToken ct)
    {
        if (replyToMessageId is not { } replyId)
        {
            return null;
        }

        var original = await db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == replyId && m.ConversationId == access.ConversationId, ct);
        if (original is null || (access.VisibleFrom is { } from && original.CreatedAt < from))
        {
            return new Error(ErrorCode.NotFound, "Die Nachricht, auf die du antwortest, gibt es nicht.");
        }

        return original.IsDeleted ? new Error(ErrorCode.Conflict, "Auf eine gelöschte Nachricht lässt sich nicht antworten.") : null;
    }

    // --- Anhänge -----------------------------------------------------------------------------------------------

    public async Task<Result<SendMessageResult>> SendAttachmentAsync(
        Guid userId, Guid conversationId, Guid clientMessageId, string? caption, Guid? replyToMessageId, UploadedFile file, CancellationToken ct)
    {
        var allowed = await conversations.RequireWriteAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var text = (caption ?? string.Empty).Trim();
        if (text.Length > Message.BodyMaxLength)
        {
            return new Error(ErrorCode.Validation, $"Der Text darf höchstens {Message.BodyMaxLength} Zeichen lang sein.");
        }

        if (await ValidateReplyAsync(allowed.Value, replyToMessageId, ct) is { } replyError)
        {
            return replyError;
        }

        // Eine Wiederholung nach Verbindungsabbruch liefert die gespeicherte Nachricht und speichert keine zweite Datei.
        if (await FindReplayAsync(userId, clientMessageId, ct) is { } replay)
        {
            return replay.ConversationId == conversationId
                ? new SendMessageResult(await ToDtoAsync(userId, allowed.Value, replay, ct), false)
                : new Error(ErrorCode.Conflict, "Diese Nachrichten-ID wurde schon für eine andere Unterhaltung verwendet.");
        }

        var processed = await processor.ProcessAsync(file.Content, file.FileName, ct);
        if (!processed.IsSuccess)
        {
            return processed.Error!;
        }

        var media = processed.Value;
        var now = Now;
        var key = FileSystemMediaStorage.NewKey(now);
        var thumbnailKey = media.Thumbnail is null ? null : key + ".thumb";
        await storage.SaveAsync(key, media.Content, ct);
        if (thumbnailKey is not null)
        {
            await storage.SaveAsync(thumbnailKey, media.Thumbnail!, ct);
        }

        var attachment = new MessageAttachment
        {
            FileName = media.FileName,
            ContentType = media.ContentType,
            Kind = media.Kind,
            SizeBytes = media.Content.Length,
            Width = media.Width,
            Height = media.Height,
            StorageKey = key,
            ThumbnailKey = thumbnailKey,
            CreatedAt = now,
        };

        var gate = Locks.GetOrAdd(conversationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (await FindReplayAsync(userId, clientMessageId, ct) is { } again)
                {
                    await DiscardFilesAsync(key, thumbnailKey);
                    return new SendMessageResult(await ToDtoAsync(userId, allowed.Value, again, ct), false);
                }

                var message = await TryStoreAsync(userId, allowed.Value, clientMessageId, text, replyToMessageId, attachment, ct);
                if (message is not null)
                {
                    await events.MessageCreatedAsync(conversationId, message, ct);
                    await UnarchiveForAsync(allowed.Value, message, ct);
                    return new SendMessageResult(await ToDtoAsync(userId, allowed.Value, message, ct), true);
                }

                // Der Anhang gehört zum gescheiterten Versuch. Für den nächsten braucht er eine frische Zeile.
                attachment = new MessageAttachment
                {
                    FileName = attachment.FileName, ContentType = attachment.ContentType, Kind = attachment.Kind,
                    SizeBytes = attachment.SizeBytes, Width = attachment.Width, Height = attachment.Height,
                    StorageKey = key, ThumbnailKey = thumbnailKey, CreatedAt = now,
                };
            }
        }
        finally
        {
            gate.Release();
        }

        // Nichts wurde gespeichert: Die Dateien würden sonst für immer herumliegen.
        await DiscardFilesAsync(key, thumbnailKey);
        return new Error(ErrorCode.Conflict, "Die Nachricht konnte gerade nicht gespeichert werden. Bitte versuche es erneut.");
    }

    private async Task DiscardFilesAsync(string key, string? thumbnailKey)
    {
        await storage.DeleteAsync(key, CancellationToken.None);
        if (thumbnailKey is not null)
        {
            await storage.DeleteAsync(thumbnailKey, CancellationToken.None);
        }
    }

    public async Task<Result<AttachmentFile>> GetAttachmentAsync(
        Guid userId, Guid conversationId, long seq, bool thumbnail, CancellationToken ct)
    {
        var allowed = await conversations.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var message = await db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.Seq == seq, ct);
        if (message is null || message.IsDeleted || (allowed.Value.VisibleFrom is { } from && message.CreatedAt < from))
        {
            return MessageNotFound;
        }

        var attachment = await db.MessageAttachments.AsNoTracking().FirstOrDefaultAsync(a => a.MessageId == message.Id, ct);
        var key = thumbnail ? attachment?.ThumbnailKey : attachment?.StorageKey;
        if (attachment is null || key is null || await storage.OpenReadAsync(key, ct) is not { } stream)
        {
            return MessageNotFound;
        }

        // Die Vorschau ist immer WebP, das Original hat den erkannten Typ. Nur Bilder zeigt der Browser selbst an.
        return thumbnail
            ? new AttachmentFile(stream, "image/webp", Path.ChangeExtension(attachment.FileName, "webp"), true)
            : new AttachmentFile(stream, attachment.ContentType, attachment.FileName, attachment.Kind == AttachmentKind.Image);
    }

    private Task<Message?> FindReplayAsync(Guid userId, Guid clientMessageId, CancellationToken ct) =>
        db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.SenderId == userId && m.ClientMessageId == clientMessageId, ct);

    /// <summary>Speichert die Nachricht mit der nächsten Nummer. <c>null</c>, wenn ein anderer Schreiber schneller war.</summary>
    private async Task<Message?> TryStoreAsync(
        Guid userId, ConversationAccess access, Guid clientMessageId, string text, Guid? replyToMessageId,
        MessageAttachment? attachment, CancellationToken ct)
    {
        var now = Now;
        var conversation = await db.Conversations.SingleAsync(c => c.Id == access.ConversationId, ct);
        var message = new Message
        {
            ConversationId = conversation.Id,
            SenderId = userId,
            Seq = conversation.LastSeq + 1,
            ClientMessageId = clientMessageId,
            Body = text,
            CreatedAt = now,
            ReplyToMessageId = replyToMessageId,
        };
        conversation.LastSeq = message.Seq;
        conversation.LastMessageAt = now;
        db.Messages.Add(message);
        if (attachment is not null)
        {
            attachment.MessageId = message.Id;
            db.MessageAttachments.Add(attachment);
        }

        // Eine Nachricht ist das Lebenszeichen der Gruppe: Sie hält die Aktivität aktuell und macht eine ruhige Gruppe wieder aktiv.
        if (access.GroupId is { } groupId)
        {
            var group = await db.Groups.SingleAsync(g => g.Id == groupId, ct);
            group.LastActivityAt = now;
            if (group.Status == GroupStatus.Inactive)
            {
                group.Status = GroupStatus.Active;
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return message;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return null;
        }
    }

    // --- Verlauf -----------------------------------------------------------------------------------------------

    public async Task<Result<MessagePageDto>> GetHistoryAsync(
        Guid userId, Guid conversationId, long? before, long? afterSeq, int limit, CancellationToken ct)
    {
        var allowed = await conversations.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var size = Math.Clamp(limit <= 0 ? DefaultPageSize : limit, 1, MaxPageSize);
        var query = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId);
        // Wer später beigetreten ist, sieht den früheren Verlauf nicht.
        if (allowed.Value.VisibleFrom is { } from)
        {
            query = query.Where(m => m.CreatedAt >= from);
        }

        List<Message> page;
        bool hasMore;
        if (afterSeq is { } after)
        {
            var rows = await query.Where(m => m.Seq > after).OrderBy(m => m.Seq).Take(size + 1).ToListAsync(ct);
            hasMore = rows.Count > size;
            page = rows.Take(size).ToList();
        }
        else
        {
            var older = query;
            if (before is { } b)
            {
                older = older.Where(m => m.Seq < b);
            }

            var rows = await older.OrderByDescending(m => m.Seq).Take(size + 1).ToListAsync(ct);
            hasMore = rows.Count > size;
            page = rows.Take(size).OrderBy(m => m.Seq).ToList();
        }

        var lastSeq = await db.Conversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.LastSeq).SingleAsync(ct);
        // Wer den Verlauf abruft, hat die Nachrichten erhalten: Das gilt als Zustellung (siehe IChatService.ListAsync).
        if (page.Count > 0)
        {
            var change = await new PointerStore(db).AdvanceAsync(userId, conversationId, page.Max(m => m.Seq), null, ct);
            await events.PointersChangedAsync(userId, conversationId, change, ct);
        }

        return new MessagePageDto(await ToDtosAsync(userId, allowed.Value, page, ct), hasMore, lastSeq);
    }

    // --- Bearbeiten und Löschen ----------------------------------------------------------------------------------

    private static readonly Error MessageNotFound = new(ErrorCode.NotFound, "Nachricht nicht gefunden.");

    /// <summary>Die Nachricht, wenn der Nutzer sie sehen darf. Was vor dem Beitritt liegt, sieht aus wie eine unbekannte Nachricht.</summary>
    private async Task<Message?> FindVisibleAsync(ConversationAccess access, long seq, CancellationToken ct)
    {
        var message = await db.Messages.FirstOrDefaultAsync(m => m.ConversationId == access.ConversationId && m.Seq == seq, ct);
        return message is null || (access.VisibleFrom is { } from && message.CreatedAt < from) ? null : message;
    }

    public async Task<Result<MessageDto>> EditAsync(Guid userId, Guid conversationId, long seq, string body, CancellationToken ct)
    {
        // Wer nicht mehr schreiben darf (schreibgeschützt, ausgetreten), ändert auch nichts mehr.
        var allowed = await conversations.RequireWriteAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        if (await FindVisibleAsync(allowed.Value, seq, ct) is not { } message)
        {
            return MessageNotFound;
        }

        if (message.SenderId != userId)
        {
            return new Error(ErrorCode.Forbidden, "Du kannst nur deine eigenen Nachrichten bearbeiten.");
        }

        if (message.IsDeleted)
        {
            return new Error(ErrorCode.Conflict, "Eine gelöschte Nachricht lässt sich nicht bearbeiten.");
        }

        var now = Now;
        var window = TimeSpan.FromMinutes(options.Value.EditWindowMinutes);
        if (now - message.CreatedAt > window)
        {
            return new Error(ErrorCode.Conflict,
                $"Du kannst eine Nachricht nur {options.Value.EditWindowMinutes} Minuten lang bearbeiten.");
        }

        var text = body.Trim();
        // Derselbe Text ändert nichts und bekommt keinen Vermerk „bearbeitet“.
        if (text != message.Body)
        {
            message.Body = text;
            message.EditedAt = now;
            await db.SaveChangesAsync(ct);
            await events.MessageEditedAsync(conversationId, message, ct);
        }

        return await ToDtoAsync(userId, allowed.Value, message, ct);
    }

    public async Task<Result> DeleteAsync(Guid userId, Guid conversationId, long seq, CancellationToken ct)
    {
        // Lesezugriff genügt: Auch wer in einem schreibgeschützten Chat nichts mehr senden darf, soll seine eigenen
        // Nachrichten zurückziehen können. Die Antwort verrät nichts über die Gründe.
        var allowed = await conversations.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        if (await FindVisibleAsync(allowed.Value, seq, ct) is not { } message)
        {
            return Result.Failure(MessageNotFound);
        }

        if (message.SenderId != userId)
        {
            var moderation = await RequireModerationAsync(userId, allowed.Value, message, ct);
            if (!moderation.IsSuccess)
            {
                return moderation;
            }
        }

        if (message.IsDeleted)
        {
            return Result.Success();
        }

        message.Body = string.Empty;
        message.DeletedAt = Now;
        message.DeletedById = userId;
        // Reaktionen auf etwas, das es nicht mehr gibt, verschwinden mit.
        db.MessageReactions.RemoveRange(db.MessageReactions.Where(r => r.MessageId == message.Id));
        var attachment = await db.MessageAttachments.FirstOrDefaultAsync(a => a.MessageId == message.Id, ct);
        if (attachment is not null)
        {
            db.MessageAttachments.Remove(attachment);
        }

        await db.SaveChangesAsync(ct);
        // Erst nach dem Speichern: Scheitert es, bleibt die Datei erhalten, und die Nachricht ist nicht gelöscht.
        if (attachment is not null)
        {
            await DiscardFilesAsync(attachment.StorageKey, attachment.ThumbnailKey);
        }

        await events.MessageDeletedAsync(conversationId, message, ct);
        return Result.Success();
    }

    /// <summary>Fremde Nachrichten löschen nur Moderatoren und Admins im Gruppenchat, und nur gegenüber niedrigeren Rollen.</summary>
    private async Task<Result> RequireModerationAsync(Guid userId, ConversationAccess access, Message message, CancellationToken ct)
    {
        var forbidden = Result.Failure(new Error(ErrorCode.Forbidden, "Du darfst diese Nachricht nicht löschen."));
        if (access.GroupId is not { } groupId)
        {
            return forbidden;
        }

        // Wer die Gruppe verlassen hat, ist kein „Ziel“ mehr, seine alten Nachrichten kann die Moderation trotzdem entfernen.
        var senderIsActive = await db.GroupMembers.AsNoTracking().AnyAsync(
            m => m.GroupId == groupId && m.UserId == message.SenderId && m.Status == GroupMemberStatus.Active, ct);
        var check = senderIsActive
            ? await groups.RequireOnMemberAsync(userId, groupId, message.SenderId, GroupPermission.DeleteMessages, ct)
            : await groups.RequireAsync(userId, groupId, GroupPermission.DeleteMessages, ct);
        return check.IsSuccess ? Result.Success() : forbidden;
    }

    // --- Reaktionen --------------------------------------------------------------------------------------------

    public async Task<Result<IReadOnlyList<ReactionDto>>> SetReactionAsync(
        Guid userId, Guid conversationId, long seq, string emoji, bool active, CancellationToken ct)
    {
        if (!Reactions.IsAllowed(emoji))
        {
            return new Error(ErrorCode.Validation, "Diese Reaktion gibt es nicht.");
        }

        // Reagieren ist eine Beteiligung am Chat: Wer nicht mehr schreiben darf, reagiert auch nicht mehr.
        var allowed = await conversations.RequireWriteAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        if (await FindVisibleAsync(allowed.Value, seq, ct) is not { } message)
        {
            return MessageNotFound;
        }

        if (message.IsDeleted)
        {
            return new Error(ErrorCode.Conflict, "Auf eine gelöschte Nachricht lässt sich nicht reagieren.");
        }

        var existing = await db.MessageReactions.FirstOrDefaultAsync(r => r.MessageId == message.Id && r.UserId == userId && r.Emoji == emoji, ct);
        var changed = false;
        if (active && existing is null)
        {
            db.MessageReactions.Add(new MessageReaction { MessageId = message.Id, UserId = userId, Emoji = emoji, CreatedAt = Now });
            changed = true;
        }
        else if (!active && existing is not null)
        {
            db.MessageReactions.Remove(existing);
            changed = true;
        }

        if (changed)
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Zwei Geräte derselben Person haben gleichzeitig dasselbe gesetzt. Das Ergebnis ist dasselbe, nur kein Ereignis.
                db.ChangeTracker.Clear();
                changed = false;
            }
        }

        if (changed)
        {
            await events.ReactionsChangedAsync(conversationId, message, ct);
        }

        var summary = await ReactionSummariesAsync(userId, [message.Id], ct);
        return summary.GetValueOrDefault(message.Id, []).ToList();
    }

    public async Task<Result<IReadOnlyList<ReactionDetailDto>>> GetReactionsAsync(
        Guid userId, Guid conversationId, long seq, CancellationToken ct)
    {
        var allowed = await conversations.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        if (await FindVisibleAsync(allowed.Value, seq, ct) is not { } message)
        {
            return MessageNotFound;
        }

        var blocked = await BlockedByAsync(userId, ct);
        var rows = await db.MessageReactions.AsNoTracking()
            .Where(r => r.MessageId == message.Id && !blocked.Contains(r.UserId))
            .OrderBy(r => r.CreatedAt)
            .Select(r => new { r.Emoji, r.UserId })
            .ToListAsync(ct);
        var ids = rows.Select(r => r.UserId).Distinct().ToList();
        var names = await db.UserProfiles.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);

        return rows.GroupBy(r => r.Emoji)
            .OrderBy(g => Reactions.Order(g.Key))
            .Select(g => new ReactionDetailDto(
                g.Key, g.Select(r => new ReactionPersonDto(r.UserId, names.GetValueOrDefault(r.UserId, "Mitglied"))).ToList()))
            .ToList();
    }

    private Task<List<Guid>> BlockedByAsync(Guid viewer, CancellationToken ct) =>
        db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == viewer).Select(b => b.BlockedUserId).ToListAsync(ct);

    /// <summary>Zähler je Nachricht und Emoji in fester Reihenfolge. Blockierte Personen zählen für den Betrachter nicht mit.</summary>
    private async Task<Dictionary<Guid, List<ReactionDto>>> ReactionSummariesAsync(Guid viewer, IReadOnlyCollection<Guid> messageIds, CancellationToken ct)
    {
        if (messageIds.Count == 0)
        {
            return [];
        }

        var blocked = await BlockedByAsync(viewer, ct);
        var rows = await db.MessageReactions.AsNoTracking()
            .Where(r => messageIds.Contains(r.MessageId) && !blocked.Contains(r.UserId))
            .Select(r => new { r.MessageId, r.UserId, r.Emoji })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.MessageId).ToDictionary(
            g => g.Key,
            g => g.GroupBy(r => r.Emoji)
                .OrderBy(e => Reactions.Order(e.Key))
                .Select(e => new ReactionDto(e.Key, e.Count(), e.Any(r => r.UserId == viewer)))
                .ToList());
    }

    public async Task<Result<Guid>> GetGroupConversationAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var allowed = await groups.RequireAsync(userId, groupId, GroupPermission.ViewGroup, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        return await provisioner.EnsureForGroupAsync(groupId, ct);
    }

    // --- Anzeige -----------------------------------------------------------------------------------------------

    private async Task<MessageDto> ToDtoAsync(Guid viewer, ConversationAccess access, Message message, CancellationToken ct) =>
        (await ToDtosAsync(viewer, access, [message], ct)).Single();

    private async Task<IReadOnlyList<MessageDto>> ToDtosAsync(
        Guid viewer, ConversationAccess access, IReadOnlyList<Message> messages, CancellationToken ct)
    {
        if (messages.Count == 0)
        {
            return [];
        }

        // Zitate: Die Originale werden gesammelt geladen. Ihre Absender brauchen ebenfalls Namen.
        var replyIds = messages.Where(m => m.ReplyToMessageId is not null).Select(m => m.ReplyToMessageId!.Value).Distinct().ToList();
        var originals = replyIds.Count == 0
            ? new Dictionary<Guid, Message>()
            : await db.Messages.AsNoTracking().Where(m => replyIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);

        var senderIds = messages.Select(m => m.SenderId).Concat(originals.Values.Select(o => o.SenderId)).Distinct().ToList();
        var names = await db.UserProfiles.AsNoTracking()
            .Where(p => senderIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);
        var blocked = await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockerId == viewer && senderIds.Contains(b.BlockedUserId))
            .Select(b => b.BlockedUserId)
            .ToListAsync(ct);
        var reactions = await ReactionSummariesAsync(viewer, messages.Where(m => !m.IsDeleted).Select(m => m.Id).ToList(), ct);
        // Anhänge der Nachrichten und der zitierten Originale (ein Zitat auf ein Foto ohne Text sagt sonst nichts).
        var messageIds = messages.Select(m => m.Id).Concat(originals.Keys).Distinct().ToList();
        var attachments = await db.MessageAttachments.AsNoTracking()
            .Where(a => messageIds.Contains(a.MessageId))
            .ToDictionaryAsync(a => a.MessageId, ct);

        // Den Stand der Zustellung und Lesung sieht nur der Absender, und nur bei eigenen Nachrichten.
        var calculator = new ReceiptCalculator(db);
        var recipients = messages.Any(m => m.SenderId == viewer)
            ? await calculator.RecipientsAsync(access, viewer, ct)
            : [];

        return messages.Select(m => ToDto(m, viewer, access, names, blocked, recipients, originals, reactions, attachments)).ToList();
    }

    private const int QuoteMaxLength = 140;

    /// <summary>Das Zitat einer Antwort. Verrät nichts, was der Anfragende nicht sehen darf (Verlauf vor dem Beitritt, Blockierte).</summary>
    private ReplyPreviewDto? ToReplyPreview(
        Message m, ConversationAccess access, IReadOnlyDictionary<Guid, string> names, IReadOnlyCollection<Guid> blocked,
        IReadOnlyDictionary<Guid, Message> originals, IReadOnlyDictionary<Guid, MessageAttachment> attachments)
    {
        if (m.ReplyToMessageId is not { } id)
        {
            return null;
        }

        if (!originals.TryGetValue(id, out var original) || original.ConversationId != m.ConversationId
            || (access.VisibleFrom is { } from && original.CreatedAt < from))
        {
            return new ReplyPreviewDto(id, 0, Guid.Empty, string.Empty, string.Empty, false, true, false);
        }

        var senderBlocked = blocked.Contains(original.SenderId);
        var flat = string.Join(' ', original.Body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        // Ohne Text zitiert eine Nachricht mit Datei diese: „Foto“ oder den Dateinamen.
        if (flat.Length == 0 && attachments.TryGetValue(original.Id, out var attachment))
        {
            flat = attachment.Kind == AttachmentKind.Image ? (language.Code == "en" ? "Photo" : "Foto") : attachment.FileName;
        }

        var text = original.IsDeleted || senderBlocked ? string.Empty
            : flat.Length > QuoteMaxLength ? flat[..(QuoteMaxLength - 1)] + "…" : flat;
        return new ReplyPreviewDto(
            id, original.Seq, original.SenderId, names.GetValueOrDefault(original.SenderId, "Mitglied"), text,
            original.IsDeleted, false, senderBlocked);
    }

    private MessageDto ToDto(
        Message m, Guid viewer, ConversationAccess access, IReadOnlyDictionary<Guid, string> names, IReadOnlyCollection<Guid> blocked,
        IReadOnlyList<ReceiptCalculator.Recipient> recipients, IReadOnlyDictionary<Guid, Message> originals,
        IReadOnlyDictionary<Guid, List<ReactionDto>> reactions, IReadOnlyDictionary<Guid, MessageAttachment> attachments)
    {
        var mine = m.SenderId == viewer;
        var outcome = mine ? ReceiptCalculator.Evaluate(recipients, m) : null;
        return new MessageDto(
            m.Id,
            m.ConversationId,
            m.Seq,
            m.SenderId,
            names.GetValueOrDefault(m.SenderId, "Mitglied"),
            m.Body,
            m.CreatedAt,
            mine,
            blocked.Contains(m.SenderId),
            mine ? m.ClientMessageId : null,
            outcome?.Status,
            outcome?.ReadCount,
            outcome?.RecipientCount,
            m.EditedAt,
            m.IsDeleted,
            m.DeletedByModeration,
            ToReplyPreview(m, access, names, blocked, originals, attachments),
            m.IsDeleted ? [] : reactions.GetValueOrDefault(m.Id, []),
            m.IsDeleted || !attachments.TryGetValue(m.Id, out var attachment)
                ? null
                : new AttachmentDto(
                    attachment.FileName, attachment.ContentType, attachment.Kind.ToString(), attachment.SizeBytes,
                    attachment.Width, attachment.Height, attachment.ThumbnailKey is not null));
    }
}
