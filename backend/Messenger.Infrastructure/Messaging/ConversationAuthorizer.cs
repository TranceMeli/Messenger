using Messenger.Application.Common;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

public sealed class ConversationAuthorizer(AppDbContext db) : IConversationAuthorizer
{
    // Eine Meldung für „gibt es nicht“ und „darfst du nicht sehen“.
    private static readonly Error NotFound = new(ErrorCode.NotFound, "Unterhaltung nicht gefunden.");

    // Bewusst neutral: Sie verrät nicht, ob die Gruppe weggefallen ist oder jemand blockiert hat.
    private static readonly Error Unavailable = new(ErrorCode.Forbidden, "In dieser Unterhaltung kannst du nicht mehr schreiben.");

    public async Task<ConversationAccess?> GetAccessAsync(Guid userId, Guid conversationId, CancellationToken ct)
    {
        var conversation = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == conversationId, ct);
        if (conversation is null)
        {
            return null;
        }

        return conversation.Type == ConversationType.Group
            ? await GroupAccessAsync(userId, conversation, ct)
            : await DirectAccessAsync(userId, conversation, ct);
    }

    private async Task<ConversationAccess?> GroupAccessAsync(Guid userId, Conversation conversation, CancellationToken ct)
    {
        var groupId = conversation.GroupId!.Value;
        var joinedAt = await db.GroupMembers.AsNoTracking()
            .Where(m => m.GroupId == groupId && m.UserId == userId && m.Status == GroupMemberStatus.Active)
            .Select(m => (DateTime?)m.JoinedAt)
            .FirstOrDefaultAsync(ct);

        // Wer nicht (mehr) aktives Mitglied ist, verliert den Zugriff vollständig, auch auf den früheren Verlauf.
        return joinedAt is null
            ? null
            : new ConversationAccess(conversation.Id, ConversationType.Group, groupId, null, joinedAt, true);
    }

    private async Task<ConversationAccess?> DirectAccessAsync(Guid userId, Conversation conversation, CancellationToken ct)
    {
        if (conversation.OtherUser(userId) is not { } other)
        {
            return null;
        }

        // Der Verlauf bleibt für beide lesbar. Schreiben geht nur, solange die Voraussetzung gilt, die auch bei der Wahl
        // der Unterhaltung galt: eine gemeinsame aktive Gruppe, und niemand hat blockiert.
        var canWrite = await CanChatPrivatelyAsync(userId, other, ct);
        return new ConversationAccess(conversation.Id, ConversationType.Direct, null, other, null, canWrite);
    }

    public async Task<bool> CanChatPrivatelyAsync(Guid userId, Guid otherUserId, CancellationToken ct) =>
        userId != otherUserId
        && await ShareActiveGroupAsync(userId, otherUserId, ct)
        && !await IsBlockedEitherWayAsync(userId, otherUserId, ct);

    private Task<bool> ShareActiveGroupAsync(Guid userId, Guid otherId, CancellationToken ct) =>
        (from a in db.GroupMembers
         join b in db.GroupMembers on a.GroupId equals b.GroupId
         where a.UserId == userId && a.Status == GroupMemberStatus.Active
               && b.UserId == otherId && b.Status == GroupMemberStatus.Active
         select a.Id).AnyAsync(ct);

    private Task<bool> IsBlockedEitherWayAsync(Guid userId, Guid otherId, CancellationToken ct) =>
        db.UserBlocks.AnyAsync(
            b => (b.BlockerId == userId && b.BlockedUserId == otherId) || (b.BlockerId == otherId && b.BlockedUserId == userId), ct);

    public async Task<Result<ConversationAccess>> RequireReadAsync(Guid userId, Guid conversationId, CancellationToken ct)
    {
        var access = await GetAccessAsync(userId, conversationId, ct);
        return access is null ? NotFound : access;
    }

    public async Task<Result<ConversationAccess>> RequireWriteAsync(Guid userId, Guid conversationId, CancellationToken ct)
    {
        var access = await GetAccessAsync(userId, conversationId, ct);
        if (access is null)
        {
            return NotFound;
        }

        return access.CanWrite ? access : Unavailable;
    }
}
