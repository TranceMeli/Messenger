using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

public sealed class ChatService(
    AppDbContext db,
    IConversationAuthorizer authorizer,
    IConversationProvisioner provisioner,
    IGroupCommandService groupCommands,
    IChatEvents events,
    TimeProvider time) : IChatService
{
    private static readonly Error NotFound = new(ErrorCode.NotFound, "Nicht gefunden.");

    private PointerStore Pointers => new(db);
    private ReceiptCalculator Receipts => new(db);

    // --- Chat-Liste --------------------------------------------------------------------------------------------

    public async Task<ConversationListDto> ListAsync(Guid userId, CancellationToken ct)
    {
        var memberships = await db.GroupMembers.AsNoTracking()
            .Where(m => m.UserId == userId && m.Status == GroupMemberStatus.Active)
            .Select(m => new { m.GroupId, m.IsMuted, m.JoinedAt, m.Group!.Name, m.Group.Topic, m.Group.Status, m.Role })
            .ToListAsync(ct);

        // Ältere Gruppen haben noch keinen Chat. Er entsteht hier beim ersten Aufruf.
        var groupIds = memberships.Select(m => m.GroupId).ToList();
        var existing = await db.Conversations.AsNoTracking()
            .Where(c => c.GroupId != null && groupIds.Contains(c.GroupId.Value))
            .ToDictionaryAsync(c => c.GroupId!.Value, c => c.Id, ct);
        foreach (var groupId in groupIds.Where(g => !existing.ContainsKey(g)))
        {
            existing[groupId] = await provisioner.EnsureForGroupAsync(groupId, ct);
        }

        var directs = await db.Conversations.AsNoTracking()
            // Eine leere Unterhaltung sieht nur, wer sie eröffnet hat. Für die andere Person erscheint sie mit der ersten Nachricht.
            .Where(c => c.Type == ConversationType.Direct && (c.UserAId == userId || c.UserBId == userId)
                        && (c.InitiatorId == null || c.InitiatorId == userId || c.LastSeq > 0))
            .ToListAsync(ct);

        var conversationIds = existing.Values.Concat(directs.Select(d => d.Id)).ToList();
        var conversations = await db.Conversations.AsNoTracking().Where(c => conversationIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var pointers = await db.ConversationMembers.AsNoTracking()
            .Where(m => m.UserId == userId && conversationIds.Contains(m.ConversationId))
            .ToDictionaryAsync(m => m.ConversationId, ct);
        var blockedByMe = await db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == userId).Select(b => b.BlockedUserId).ToListAsync(ct);

        var otherIds = directs.Select(d => d.OtherUser(userId)!.Value).ToList();
        var names = await db.UserProfiles.AsNoTracking().Where(p => otherIds.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);

        var items = new List<ConversationSummaryDto>();
        foreach (var m in memberships)
        {
            var conversation = conversations[existing[m.GroupId]];
            items.Add(await SummaryAsync(userId, conversation, m.Name, m.Topic.ToString(), m.GroupId, null, m.IsMuted,
                m.Status == GroupStatus.Inactive, m.JoinedAt, pointers, blockedByMe, ct,
                canDeleteForOthers: GroupPermissions.Has(m.Role, GroupPermission.DeleteMessages)));
        }

        foreach (var direct in directs)
        {
            var other = direct.OtherUser(userId)!.Value;
            var muted = pointers.TryGetValue(direct.Id, out var p) && p.IsMuted;
            items.Add(await SummaryAsync(userId, conversations[direct.Id], names.GetValueOrDefault(other, "Mitglied"), null, null, other,
                muted, false, null, pointers, blockedByMe, ct, await SharedGroupNameAsync(userId, other, ct)));
        }

        // Der Abruf der Liste gilt als Zustellung der neuesten Nachrichten (siehe Verlauf).
        foreach (var item in items.Where(i => i.LastMessage is not null))
        {
            var change = await Pointers.AdvanceAsync(userId, item.Id, item.LastMessage!.Seq, null, ct);
            await events.PointersChangedAsync(userId, item.Id, change, ct);
        }

        var ordered = items.OrderByDescending(i => i.ActivityAt).ThenBy(i => i.Title).ToList();
        // Stumme und archivierte Chats machen das Badge nicht größer. Ein neuer Eingang holt einen nicht stummen Chat ohnehin zurück.
        return new ConversationListDto(ordered, ordered.Where(i => !i.IsMuted && !i.IsArchived).Sum(i => i.UnreadCount));
    }

    private async Task<ConversationSummaryDto> SummaryAsync(
        Guid userId, Conversation conversation, string title, string? topic, Guid? groupId, Guid? otherUserId, bool muted, bool quiet,
        DateTime? joinedAt, IReadOnlyDictionary<Guid, ConversationMember> pointers, IReadOnlyCollection<Guid> blockedByMe, CancellationToken ct,
        string? sharedGroupName = null, bool canDeleteForOthers = false)
    {
        var access = await authorizer.GetAccessAsync(userId, conversation.Id, ct);
        pointers.TryGetValue(conversation.Id, out var pointer);
        var readTo = pointer?.LastReadSeq ?? 0;

        // Nur Nachrichten ab dem Beitritt zählen, und Nachrichten blockierter Personen machen kein Ungelesen-Badge.
        var visible = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversation.Id);
        if (joinedAt is { } from)
        {
            visible = visible.Where(m => m.CreatedAt >= from);
        }

        var unread = await visible.CountAsync(m => m.Seq > readTo && m.SenderId != userId && !blockedByMe.Contains(m.SenderId), ct);
        var last = await visible.OrderByDescending(m => m.Seq).FirstOrDefaultAsync(ct);

        LastMessageDto? lastDto = null;
        if (last is not null && access is not null)
        {
            var senderName = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == last.SenderId).Select(p => p.DisplayName).FirstOrDefaultAsync(ct) ?? "Mitglied";
            string? status = null;
            if (last.SenderId == userId)
            {
                status = ReceiptCalculator.Evaluate(await Receipts.RecipientsAsync(access, userId, ct), last).Status;
            }

            lastDto = new LastMessageDto(last.Seq, last.Body, last.SenderId, senderName, last.SenderId == userId,
                blockedByMe.Contains(last.SenderId), last.CreatedAt, status, last.IsDeleted, last.DeletedByModeration,
                await db.MessageAttachments.AsNoTracking().Where(a => a.MessageId == last.Id).Select(a => a.Kind.ToString()).FirstOrDefaultAsync(ct));
        }

        return new ConversationSummaryDto(
            conversation.Id,
            conversation.Type.ToString(),
            title,
            groupId,
            otherUserId,
            topic,
            lastDto,
            unread,
            muted,
            access?.CanWrite ?? false,
            quiet,
            last?.CreatedAt ?? joinedAt ?? conversation.CreatedAt,
            readTo,
            sharedGroupName,
            canDeleteForOthers,
            pointer?.IsArchived ?? false,
            pointer?.PinnedAt);
    }

    /// <summary>Name einer gemeinsamen aktiven Gruppe für „Ihr kennt euch aus …“. Bei mehreren die alphabetisch erste.</summary>
    private Task<string?> SharedGroupNameAsync(Guid userId, Guid otherId, CancellationToken ct) =>
        (from a in db.GroupMembers.AsNoTracking()
         join b in db.GroupMembers.AsNoTracking() on a.GroupId equals b.GroupId
         where a.UserId == userId && a.Status == GroupMemberStatus.Active
               && b.UserId == otherId && b.Status == GroupMemberStatus.Active
         orderby a.Group!.Name
         select a.Group!.Name).FirstOrDefaultAsync(ct);

    // --- Unterhaltung starten ----------------------------------------------------------------------------------

    private static readonly Error PersonNotFound = new(ErrorCode.NotFound, "Diese Person wurde nicht gefunden.");

    public async Task<Result<Guid>> StartDirectAsync(Guid userId, Guid otherUserId, CancellationToken ct)
    {
        if (userId == otherUserId)
        {
            return new Error(ErrorCode.Validation, "Du kannst dir nicht selbst schreiben.");
        }

        // Eine vorhandene Unterhaltung lässt sich immer öffnen: Der Verlauf gehört beiden, auch wenn sie jetzt schreibgeschützt ist.
        var (a, b) = Conversation.Sorted(userId, otherUserId);
        var existing = await db.Conversations.AsNoTracking()
            .Where(c => c.UserAId == a && c.UserBId == b)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (existing is { } id)
        {
            return id;
        }

        // Neu anlegen geht nur unter den Bedingungen, unter denen auch geschrieben werden darf. Alle Fehlschläge sehen gleich aus.
        if (!await authorizer.CanChatPrivatelyAsync(userId, otherUserId, ct))
        {
            return PersonNotFound;
        }

        return await provisioner.EnsureDirectAsync(userId, otherUserId, ct, userId);
    }

    // --- Lesen und Zustellen -----------------------------------------------------------------------------------

    public Task<Result> MarkReadAsync(Guid userId, Guid conversationId, long upToSeq, CancellationToken ct) =>
        MarkAsync(userId, conversationId, upToSeq, read: true, ct);

    public Task<Result> MarkDeliveredAsync(Guid userId, Guid conversationId, long upToSeq, CancellationToken ct) =>
        MarkAsync(userId, conversationId, upToSeq, read: false, ct);

    private async Task<Result> MarkAsync(Guid userId, Guid conversationId, long upToSeq, bool read, CancellationToken ct)
    {
        var allowed = await authorizer.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        // Über die letzte Nachricht hinaus gibt es nichts zu markieren. So kann niemand Zeiger in die Zukunft setzen.
        var lastSeq = await db.Conversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.LastSeq).SingleAsync(ct);
        var target = Math.Min(upToSeq, lastSeq);
        var change = await Pointers.AdvanceAsync(userId, conversationId, read ? null : target, read ? target : null, ct);
        await events.PointersChangedAsync(userId, conversationId, change, ct);
        return Result.Success();
    }

    public async Task<Result<MessageReceiptsDto>> GetReceiptsAsync(Guid userId, Guid conversationId, long seq, CancellationToken ct)
    {
        var allowed = await authorizer.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var message = await db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.Seq == seq, ct);
        // Nur der Absender sieht, wer seine Nachricht gelesen hat. Für alle anderen gibt es diese Auskunft nicht.
        if (message is null || message.SenderId != userId)
        {
            return NotFound;
        }

        var applicable = ReceiptCalculator.Applicable(await Receipts.RecipientsAsync(allowed.Value, userId, ct), message);
        var ids = applicable.Select(r => r.UserId).ToList();
        var names = await db.UserProfiles.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);
        ReceiptPersonDto Person(ReceiptCalculator.Recipient r) => new(r.UserId, names.GetValueOrDefault(r.UserId, "Mitglied"));

        var readBy = applicable.Where(r => ReceiptCalculator.HasRead(r, message)).OrderBy(r => Person(r).DisplayName).Select(Person).ToList();
        var deliveredOnly = applicable.Where(r => !ReceiptCalculator.HasRead(r, message) && ReceiptCalculator.HasReceived(r, message))
            .OrderBy(r => Person(r).DisplayName).Select(Person).ToList();
        var pending = applicable.Count - readBy.Count - deliveredOnly.Count;
        return new MessageReceiptsDto(seq, readBy, deliveredOnly, pending);
    }

    // --- Stummschalten -----------------------------------------------------------------------------------------

    public async Task<Result> SetMutedAsync(Guid userId, Guid conversationId, bool muted, CancellationToken ct)
    {
        var allowed = await authorizer.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        // Gruppenchats teilen sich die Stummschaltung mit der Gruppe, damit es nur eine Wahrheit gibt.
        if (allowed.Value.GroupId is { } groupId)
        {
            return await groupCommands.SetMutedAsync(userId, groupId, muted, ct);
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var member = await db.ConversationMembers.SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == userId, ct);
            var created = member is null;
            if (member is null)
            {
                member = new ConversationMember { ConversationId = conversationId, UserId = userId };
                db.ConversationMembers.Add(member);
            }

            if (!created && member.IsMuted == muted)
            {
                return Result.Success();
            }

            member.IsMuted = muted;
            try
            {
                await db.SaveChangesAsync(ct);
                return Result.Success();
            }
            catch (DbUpdateException) when (created && attempt == 0)
            {
                db.ChangeTracker.Clear();
            }
        }

        return Result.Success();
    }

    // --- Archiv und Anheften -----------------------------------------------------------------------------------

    public async Task<Result> SetArchivedAsync(Guid userId, Guid conversationId, bool archived, CancellationToken ct)
    {
        // Lesezugriff genügt: Auch einen schreibgeschützten Chat darf man wegräumen.
        var allowed = await authorizer.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        var changed = await UpdateMemberAsync(userId, conversationId, member =>
        {
            if (member.IsArchived == archived && !(archived && member.PinnedAt is not null))
            {
                return false;
            }

            member.IsArchived = archived;
            // Was archiviert ist, steht nicht oben. Beides zugleich wäre widersprüchlich.
            if (archived)
            {
                member.PinnedAt = null;
            }

            return true;
        }, ct);

        if (changed)
        {
            await events.ListChangedAsync([userId], conversationId, ct);
        }

        return Result.Success();
    }

    public async Task<Result> SetPinnedAsync(Guid userId, Guid conversationId, bool pinned, CancellationToken ct)
    {
        var allowed = await authorizer.RequireReadAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        if (pinned && await PinnedCountAsync(userId, conversationId, ct) >= ConversationMember.MaxPinned)
        {
            return Result.Failure(new Error(ErrorCode.Conflict,
                $"Du kannst höchstens {ConversationMember.MaxPinned} Chats anheften. Löse zuerst einen anderen."));
        }

        var now = time.GetUtcNow().UtcDateTime;
        var changed = await UpdateMemberAsync(userId, conversationId, member =>
        {
            if (pinned)
            {
                if (member.PinnedAt is not null && !member.IsArchived)
                {
                    return false;
                }

                member.PinnedAt ??= now;
                // Wer anheftet, will den Chat sehen: Er kommt aus dem Archiv zurück.
                member.IsArchived = false;
                return true;
            }

            if (member.PinnedAt is null)
            {
                return false;
            }

            member.PinnedAt = null;
            return true;
        }, ct);

        if (changed)
        {
            await events.ListChangedAsync([userId], conversationId, ct);
        }

        return Result.Success();
    }

    /// <summary>
    /// Wie viele Unterhaltungen der Nutzer schon angeheftet hat, ohne die gerade gemeinte. Es zählen nur Chats, die er noch
    /// sieht: Angeheftete Gruppen, die er verlassen hat, blockieren sonst unsichtbar einen Platz.
    /// </summary>
    private async Task<int> PinnedCountAsync(Guid userId, Guid exceptConversationId, CancellationToken ct)
    {
        var pinnedIds = await db.ConversationMembers.AsNoTracking()
            .Where(m => m.UserId == userId && m.PinnedAt != null && m.ConversationId != exceptConversationId)
            .Select(m => m.ConversationId)
            .ToListAsync(ct);
        if (pinnedIds.Count == 0)
        {
            return 0;
        }

        return await db.Conversations.AsNoTracking().CountAsync(c =>
            pinnedIds.Contains(c.Id)
            && ((c.Type == ConversationType.Direct && (c.UserAId == userId || c.UserBId == userId))
                || (c.Type == ConversationType.Group
                    && db.GroupMembers.Any(g => g.GroupId == c.GroupId && g.UserId == userId && g.Status == GroupMemberStatus.Active))), ct);
    }

    /// <summary>Ändert die persönliche Zeile des Nutzers, legt sie bei Bedarf an und wiederholt, wenn zwei Aufrufe sie gleichzeitig anlegen.</summary>
    private async Task<bool> UpdateMemberAsync(Guid userId, Guid conversationId, Func<ConversationMember, bool> change, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var member = await db.ConversationMembers.SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == userId, ct);
            var created = member is null;
            if (member is null)
            {
                member = new ConversationMember { ConversationId = conversationId, UserId = userId };
            }

            if (!change(member))
            {
                return false;
            }

            if (created)
            {
                db.ConversationMembers.Add(member);
            }

            try
            {
                await db.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateException) when (created && attempt == 0)
            {
                db.ChangeTracker.Clear();
            }
        }

        return false;
    }
}
