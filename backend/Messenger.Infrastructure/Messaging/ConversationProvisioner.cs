using Messenger.Application.Messaging;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

public sealed class ConversationProvisioner(AppDbContext db, TimeProvider time) : IConversationProvisioner
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Guid> EnsureForGroupAsync(Guid groupId, CancellationToken ct)
    {
        var existing = await FindGroupAsync(groupId, ct);
        if (existing is { } id)
        {
            return id;
        }

        var conversation = Conversation.ForGroup(groupId, Now);
        db.Conversations.Add(conversation);
        try
        {
            await db.SaveChangesAsync(ct);
            return conversation.Id;
        }
        catch (DbUpdateException)
        {
            // Ein gleichzeitiger Aufruf war schneller. Der eindeutige Index hat unseren abgelehnt, also gibt es den Chat jetzt.
            db.Entry(conversation).State = EntityState.Detached;
            return await FindGroupAsync(groupId, ct) ?? throw new InvalidOperationException("Gruppenchat konnte nicht angelegt werden.");
        }
    }

    public async Task<Guid> EnsureDirectAsync(Guid firstUserId, Guid secondUserId, CancellationToken ct, Guid? initiatorId = null)
    {
        if (firstUserId == secondUserId)
        {
            throw new ArgumentException("Eine private Unterhaltung braucht zwei verschiedene Personen.");
        }

        var (a, b) = Conversation.Sorted(firstUserId, secondUserId);
        var existing = await FindDirectAsync(a, b, ct);
        if (existing is { } id)
        {
            return id;
        }

        var conversation = Conversation.Direct(a, b, Now, initiatorId);
        db.Conversations.Add(conversation);
        try
        {
            await db.SaveChangesAsync(ct);
            return conversation.Id;
        }
        catch (DbUpdateException)
        {
            db.Entry(conversation).State = EntityState.Detached;
            return await FindDirectAsync(a, b, ct) ?? throw new InvalidOperationException("Unterhaltung konnte nicht angelegt werden.");
        }
    }

    private async Task<Guid?> FindGroupAsync(Guid groupId, CancellationToken ct) =>
        await db.Conversations.AsNoTracking().Where(c => c.GroupId == groupId).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);

    private async Task<Guid?> FindDirectAsync(Guid a, Guid b, CancellationToken ct) =>
        await db.Conversations.AsNoTracking().Where(c => c.UserAId == a && c.UserBId == b).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
}
