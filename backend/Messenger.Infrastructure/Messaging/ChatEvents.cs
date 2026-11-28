using System.Collections.Concurrent;
using Messenger.Application.Messaging;
using Messenger.Application.Push;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Profiles;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

public sealed class ChatEvents(
    AppDbContext db,
    IConversationAuthorizer authorizer,
    IRealtimeSender sender,
    IPushQueue push,
    TimeProvider time) : IChatEvents
{
    /// <summary>Mindestabstand zwischen zwei weitergegebenen „tippt“-Hinweisen derselben Person in derselben Unterhaltung.</summary>
    public static readonly TimeSpan TypingInterval = TimeSpan.FromSeconds(2);

    private static readonly ConcurrentDictionary<(Guid User, Guid Conversation), DateTime> LastTyping = new();

    // --- Zielgruppen -------------------------------------------------------------------------------------------

    /// <summary>Alle, die die Unterhaltung jetzt lesen dürfen: aktive Gruppenmitglieder oder die beiden Personen.</summary>
    private async Task<List<Guid>> AudienceAsync(Conversation conversation, CancellationToken ct)
    {
        if (conversation.Type == ConversationType.Direct)
        {
            return [conversation.UserAId!.Value, conversation.UserBId!.Value];
        }

        return await db.GroupMembers.AsNoTracking()
            .Where(m => m.GroupId == conversation.GroupId && m.Status == GroupMemberStatus.Active)
            .Select(m => m.UserId)
            .ToListAsync(ct);
    }

    private Task<Conversation?> FindAsync(Guid conversationId, CancellationToken ct) =>
        db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == conversationId, ct);

    // --- Nachricht ---------------------------------------------------------------------------------------------

    public async Task MessageCreatedAsync(Guid conversationId, Message message, CancellationToken ct)
    {
        if (await FindAsync(conversationId, ct) is not { } conversation)
        {
            return;
        }

        var name = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == message.SenderId)
            .Select(p => p.DisplayName).FirstOrDefaultAsync(ct) ?? "Mitglied";
        var audience = await AudienceAsync(conversation, ct);
        var hasAttachment = await db.MessageAttachments.AsNoTracking().AnyAsync(a => a.MessageId == message.Id, ct);
        await sender.SendAsync(audience, "MessageCreated",
            new MessageCreatedEvent(conversationId, message.Id, message.Seq, message.SenderId, name, message.Body, message.CreatedAt,
                message.ReplyToMessageId, hasAttachment), ct);

        // Mitteilungen für Geräte, die nicht offen sind. Sie laufen im Hintergrund und stören das Senden nie.
        push.Enqueue(new PushJob(conversationId, message.Id, message.SenderId));
    }

    public async Task MessageEditedAsync(Guid conversationId, Message message, CancellationToken ct)
    {
        if (await FindAsync(conversationId, ct) is not { } conversation || message.EditedAt is not { } editedAt)
        {
            return;
        }

        var audience = await AudienceAsync(conversation, ct);
        await sender.SendAsync(audience, "MessageEdited",
            new MessageEditedEvent(conversationId, message.Id, message.Seq, message.Body, editedAt), ct);
    }

    public async Task MessageDeletedAsync(Guid conversationId, Message message, CancellationToken ct)
    {
        if (await FindAsync(conversationId, ct) is not { } conversation)
        {
            return;
        }

        var audience = await AudienceAsync(conversation, ct);
        await sender.SendAsync(audience, "MessageDeleted",
            new MessageDeletedEvent(conversationId, message.Id, message.Seq, message.DeletedByModeration), ct);
    }

    public async Task ReactionsChangedAsync(Guid conversationId, Message message, CancellationToken ct)
    {
        if (await FindAsync(conversationId, ct) is not { } conversation)
        {
            return;
        }

        var audience = await AudienceAsync(conversation, ct);
        await sender.SendAsync(audience, "ReactionsChanged", new ReactionsChangedEvent(conversationId, message.Id, message.Seq), ct);
    }

    public Task ListChangedAsync(IReadOnlyCollection<Guid> userIds, Guid conversationId, CancellationToken ct) =>
        userIds.Count == 0
            ? Task.CompletedTask
            : sender.SendAsync(userIds, "ConversationChanged", new ConversationChangedEvent(conversationId, null, "ListChanged"), ct);

    // --- Status ------------------------------------------------------------------------------------------------

    public async Task PointersChangedAsync(Guid readerId, Guid conversationId, PointerChange change, CancellationToken ct)
    {
        if (!change.Changed || await FindAsync(conversationId, ct) is not { } conversation)
        {
            return;
        }

        // Betroffen sind die Nachrichten, deren Stand sich geändert hat. Gelesen reicht nie weiter als zugestellt.
        var from = Math.Min(change.OldRead, change.OldDelivered);
        var to = Math.Max(change.NewDelivered, change.NewRead);
        var senders = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Seq > from && m.Seq <= to && m.SenderId != readerId)
            .Select(m => m.SenderId)
            .Distinct()
            .ToListAsync(ct);
        if (senders.Count == 0)
        {
            return;
        }

        // Nur Absender, die noch Zugriff haben und die der Leser nicht blockiert hat (siehe Empfänger bei den Lesebestätigungen).
        var audience = await AudienceAsync(conversation, ct);
        var blockedByReader = await db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == readerId).Select(b => b.BlockedUserId).ToListAsync(ct);
        var targets = senders.Where(s => audience.Contains(s) && !blockedByReader.Contains(s)).ToList();
        if (targets.Count > 0)
        {
            await sender.SendAsync(targets, "StatusChanged",
                new StatusChangedEvent(conversationId, readerId, change.NewDelivered, change.NewRead), ct);
        }
    }

    // --- Mitgliedschaft ----------------------------------------------------------------------------------------

    public async Task GroupMemberLeftAsync(Guid groupId, Guid userId, CancellationToken ct)
    {
        var conversationId = await GroupConversationIdAsync(groupId, ct);
        // Der Ausgetretene verliert den Zugriff serverseitig sofort. Das Ereignis lässt seine Oberfläche nachziehen.
        await sender.SendAsync([userId], "ConversationChanged", new ConversationChangedEvent(conversationId, groupId, "Revoked"), ct);
        await NotifyRemainingAsync(groupId, conversationId, except: userId, ct);
    }

    public async Task GroupMemberJoinedAsync(Guid groupId, Guid userId, CancellationToken ct)
    {
        var conversationId = await GroupConversationIdAsync(groupId, ct);
        await sender.SendAsync([userId], "ConversationChanged", new ConversationChangedEvent(conversationId, groupId, "Joined"), ct);
        await NotifyRemainingAsync(groupId, conversationId, except: userId, ct);
    }

    private async Task NotifyRemainingAsync(Guid groupId, Guid? conversationId, Guid except, CancellationToken ct)
    {
        var others = (await db.GroupMembers.AsNoTracking()
                .Where(m => m.GroupId == groupId && m.Status == GroupMemberStatus.Active && m.UserId != except)
                .Select(m => m.UserId).ToListAsync(ct));
        if (others.Count > 0)
        {
            await sender.SendAsync(others, "ConversationChanged", new ConversationChangedEvent(conversationId, groupId, "MembersChanged"), ct);
        }
    }

    private Task<Guid?> GroupConversationIdAsync(Guid groupId, CancellationToken ct) =>
        db.Conversations.AsNoTracking().Where(c => c.GroupId == groupId).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);

    public async Task BlockChangedAsync(Guid blockerId, Guid blockedUserId, CancellationToken ct)
    {
        var (a, b) = Conversation.Sorted(blockerId, blockedUserId);
        var conversationId = await db.Conversations.AsNoTracking()
            .Where(c => c.UserAId == a && c.UserBId == b).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        if (conversationId is not null)
        {
            // Bewusst nur an die blockierende Person: Die blockierte erfährt es nicht durch ein Ereignis.
            await sender.SendAsync([blockerId], "ConversationChanged", new ConversationChangedEvent(conversationId, null, "WritingChanged"), ct);
        }
    }

    // --- Tippen ------------------------------------------------------------------------------------------------

    public async Task<bool> TypingAsync(Guid userId, Guid conversationId, CancellationToken ct)
    {
        // Wer nicht schreiben darf, tippt auch nicht: Das gilt für Fremde, Ausgetretene und schreibgeschützte Unterhaltungen.
        var allowed = await authorizer.RequireWriteAsync(userId, conversationId, ct);
        if (!allowed.IsSuccess)
        {
            return false;
        }

        // Wer keine Tippanzeige sendet, sendet keine. Der Server entscheidet, nicht die Oberfläche.
        if ((await SettingsService.WithoutTypingAsync(db, [userId], ct)).Contains(userId))
        {
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var key = (userId, conversationId);
        if (LastTyping.TryGetValue(key, out var last) && now - last < TypingInterval)
        {
            return false;
        }

        LastTyping[key] = now;
        if (await FindAsync(conversationId, ct) is not { } conversation)
        {
            return false;
        }

        var audience = await AudienceAsync(conversation, ct);
        var blockedTheTyper = await db.UserBlocks.AsNoTracking().Where(b => b.BlockedUserId == userId).Select(b => b.BlockerId).ToListAsync(ct);
        // Wer selbst keine Tippanzeige sendet, sieht auch keine fremde.
        var withoutTyping = await SettingsService.WithoutTypingAsync(db, audience, ct);
        var targets = audience.Where(u => u != userId && !blockedTheTyper.Contains(u) && !withoutTyping.Contains(u)).ToList();
        if (targets.Count == 0)
        {
            return true;
        }

        var name = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == userId).Select(p => p.DisplayName).FirstOrDefaultAsync(ct) ?? "Mitglied";
        await sender.SendAsync(targets, "Typing", new TypingEvent(conversationId, userId, name), ct);
        return true;
    }
}

/// <summary>Sendet nichts. Gilt, wo kein Echtzeitweg eingerichtet ist (etwa in Werkzeugen ohne Web-Host).</summary>
public sealed class NullRealtimeSender : IRealtimeSender
{
    public Task SendAsync(IReadOnlyCollection<Guid> userIds, string method, object payload, CancellationToken ct) => Task.CompletedTask;
}
