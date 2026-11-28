using Messenger.Application.Messaging;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Profiles;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

/// <summary>Verwaltet die Zustell- und Lesezeiger eines Nutzers. Sie wandern nur vorwärts, Wiederholungen ändern nichts.</summary>
internal sealed class PointerStore(AppDbContext db)
{
    /// <summary>
    /// Setzt die Zeiger eines Nutzers höchstens nach oben und liefert, was sich verändert hat. Damit löst der Aufrufer
    /// Echtzeit-Ereignisse aus.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Ein Lesezeiger zieht den Zustellzeiger mit: Was gelesen ist, ist auch angekommen.</item>
    /// <item>Die Erhöhung läuft in der Datenbank (<c>max(alt, neu)</c>), nicht über Lesen und Schreiben. Zwei gleichzeitige
    /// Aufrufe mit 3 und 5 dürfen nie dazu führen, dass die 3 die 5 überschreibt.</item>
    /// <item>Als „gelesen“ gilt, was andere sehen dürfen (<c>LastReadSharedSeq</c>). Wer Lesebestätigungen abgeschaltet hat,
    /// bewegt nur den eigenen Zeiger, die anderen erfahren nichts.</item>
    /// </list>
    /// </remarks>
    public async Task<PointerChange> AdvanceAsync(Guid userId, Guid conversationId, long? deliveredTo, long? readTo, CancellationToken ct)
    {
        var delivered = deliveredTo ?? 0;
        var read = readTo ?? 0;
        var before = await CurrentAsync(userId, conversationId, ct);

        // Ein Zeiger bei 0 ist keine Information, dafür entsteht keine Zeile.
        if (delivered <= 0 && read <= 0)
        {
            return before;
        }

        await EnsureRowAsync(userId, conversationId, ct);
        var rows = db.ConversationMembers.Where(m => m.ConversationId == conversationId && m.UserId == userId);

        if (read > 0)
        {
            await rows.ExecuteUpdateAsync(s => s
                .SetProperty(m => m.LastReadSeq, m => m.LastReadSeq < read ? read : m.LastReadSeq)
                .SetProperty(m => m.LastDeliveredSeq, m => m.LastDeliveredSeq < read ? read : m.LastDeliveredSeq), ct);

            // Der geteilte Zeiger folgt nur, solange der Nutzer Lesebestätigungen sendet.
            if (!(await SettingsService.WithoutReceiptsAsync(db, [userId], ct)).Contains(userId))
            {
                await rows.ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.LastReadSharedSeq, m => m.LastReadSharedSeq < read ? read : m.LastReadSharedSeq), ct);
            }
        }

        if (delivered > 0)
        {
            await rows.ExecuteUpdateAsync(s => s
                .SetProperty(m => m.LastDeliveredSeq, m => m.LastDeliveredSeq < delivered ? delivered : m.LastDeliveredSeq), ct);
        }

        var after = await CurrentAsync(userId, conversationId, ct);
        return new PointerChange(before.NewDelivered, after.NewDelivered, before.NewRead, after.NewRead);
    }

    private async Task<PointerChange> CurrentAsync(Guid userId, Guid conversationId, CancellationToken ct)
    {
        var row = await db.ConversationMembers.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.UserId == userId)
            .Select(m => new { m.LastDeliveredSeq, m.LastReadSharedSeq })
            .FirstOrDefaultAsync(ct);
        var delivered = row?.LastDeliveredSeq ?? 0;
        var read = row?.LastReadSharedSeq ?? 0;
        return new PointerChange(delivered, delivered, read, read);
    }

    private async Task EnsureRowAsync(Guid userId, Guid conversationId, CancellationToken ct)
    {
        if (await db.ConversationMembers.AnyAsync(m => m.ConversationId == conversationId && m.UserId == userId, ct))
        {
            return;
        }

        db.ConversationMembers.Add(new ConversationMember { ConversationId = conversationId, UserId = userId });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Ein gleichzeitiger Aufruf hat die Zeile zuerst angelegt (eindeutiger Index). Genau die wird jetzt erhöht.
            db.ChangeTracker.Clear();
        }
    }
}
