using System.Collections.Concurrent;
using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

public sealed class MessageService(
    AppDbContext db,
    IConversationAuthorizer conversations,
    IConversationProvisioner provisioner,
    IGroupAuthorizer groups,
    IChatEvents events,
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
        Guid userId, Guid conversationId, Guid clientMessageId, string body, CancellationToken ct)
    {
        var allowed = await conversations.RequireWriteAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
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

                var message = await TryStoreAsync(userId, allowed.Value, clientMessageId, text, ct);
                if (message is not null)
                {
                    // Erst nach dem Speichern melden: Ein Client, der das Ereignis bekommt, findet die Nachricht per REST.
                    await events.MessageCreatedAsync(conversationId, message, ct);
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

    private Task<Message?> FindReplayAsync(Guid userId, Guid clientMessageId, CancellationToken ct) =>
        db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.SenderId == userId && m.ClientMessageId == clientMessageId, ct);

    /// <summary>Speichert die Nachricht mit der nächsten Nummer. <c>null</c>, wenn ein anderer Schreiber schneller war.</summary>
    private async Task<Message?> TryStoreAsync(Guid userId, ConversationAccess access, Guid clientMessageId, string text, CancellationToken ct)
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
        };
        conversation.LastSeq = message.Seq;
        conversation.LastMessageAt = now;
        db.Messages.Add(message);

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

        var senderIds = messages.Select(m => m.SenderId).Distinct().ToList();
        var names = await db.UserProfiles.AsNoTracking()
            .Where(p => senderIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);
        var blocked = await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockerId == viewer && senderIds.Contains(b.BlockedUserId))
            .Select(b => b.BlockedUserId)
            .ToListAsync(ct);

        // Den Stand der Zustellung und Lesung sieht nur der Absender, und nur bei eigenen Nachrichten.
        var calculator = new ReceiptCalculator(db);
        var recipients = messages.Any(m => m.SenderId == viewer)
            ? await calculator.RecipientsAsync(access, viewer, ct)
            : [];

        return messages.Select(m => ToDto(m, viewer, names, blocked, recipients)).ToList();
    }

    private static MessageDto ToDto(
        Message m, Guid viewer, IReadOnlyDictionary<Guid, string> names, IReadOnlyCollection<Guid> blocked,
        IReadOnlyList<ReceiptCalculator.Recipient> recipients)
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
            outcome?.RecipientCount);
    }
}
