using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Profiles;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Messaging;

/// <summary>
/// Berechnet aus den Zeigern der Empfänger, wie weit eine eigene Nachricht gekommen ist. Statt einer Zeile pro
/// Nachricht und Empfänger genügt der Vergleich mit <c>LastDeliveredSeq</c> und <c>LastReadSharedSeq</c>.
/// </summary>
internal sealed class ReceiptCalculator(AppDbContext db)
{
    public sealed record Recipient(Guid UserId, DateTime? JoinedAt, long Delivered, long Read);

    public sealed record Outcome(string Status, int ReadCount, int RecipientCount);

    /// <summary>
    /// Die Empfänger einer Nachricht des <paramref name="sender"/> mit ihrem Stand: bei Gruppen alle aktiven Mitglieder
    /// außer ihm, bei privaten Unterhaltungen die andere Person.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Wer den Absender blockiert hat, zählt nicht mit. So wird weder sein Leseverhalten noch die Blockade sichtbar.</item>
    /// <item>Als gelesen gilt, was der Empfänger bestätigt hat (<c>LastReadSharedSeq</c>).</item>
    /// <item>Hat der Absender selbst Lesebestätigungen abgeschaltet, sieht er nie jemanden als gelesen, nur als zugestellt.</item>
    /// </list>
    /// </remarks>
    public async Task<IReadOnlyList<Recipient>> RecipientsAsync(ConversationAccess access, Guid sender, CancellationToken ct)
    {
        List<(Guid UserId, DateTime? JoinedAt)> people;
        if (access.Type == ConversationType.Group)
        {
            people = (await db.GroupMembers.AsNoTracking()
                    .Where(m => m.GroupId == access.GroupId && m.Status == GroupMemberStatus.Active && m.UserId != sender)
                    .Select(m => new { m.UserId, m.JoinedAt })
                    .ToListAsync(ct))
                .Select(m => (m.UserId, (DateTime?)m.JoinedAt)).ToList();
        }
        else
        {
            people = access.OtherUserId is { } other ? [(other, null)] : [];
        }

        if (people.Count == 0)
        {
            return [];
        }

        var ids = people.Select(p => p.UserId).ToList();
        var blockers = await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockedUserId == sender && ids.Contains(b.BlockerId))
            .Select(b => b.BlockerId)
            .ToListAsync(ct);
        var pointers = await db.ConversationMembers.AsNoTracking()
            .Where(m => m.ConversationId == access.ConversationId && ids.Contains(m.UserId))
            .ToDictionaryAsync(m => m.UserId, ct);
        var viewerSeesReads = !(await SettingsService.WithoutReceiptsAsync(db, [sender], ct)).Contains(sender);

        return people
            .Where(p => !blockers.Contains(p.UserId))
            .Select(p => pointers.TryGetValue(p.UserId, out var m)
                ? new Recipient(p.UserId, p.JoinedAt, m.LastDeliveredSeq, viewerSeesReads ? m.LastReadSharedSeq : 0)
                : new Recipient(p.UserId, p.JoinedAt, 0, 0))
            .ToList();
    }

    /// <summary>Empfänger, die die Nachricht überhaupt sehen konnten (bei Gruppen: schon Mitglied, als sie gesendet wurde).</summary>
    public static IReadOnlyList<Recipient> Applicable(IReadOnlyList<Recipient> recipients, Message message) =>
        recipients.Where(r => r.JoinedAt is null || r.JoinedAt <= message.CreatedAt).ToList();

    public static bool HasRead(Recipient r, Message m) => r.Read >= m.Seq;

    public static bool HasReceived(Recipient r, Message m) => r.Delivered >= m.Seq || r.Read >= m.Seq;

    public static Outcome Evaluate(IReadOnlyList<Recipient> recipients, Message message)
    {
        var applicable = Applicable(recipients, message);
        var read = applicable.Count(r => HasRead(r, message));
        var received = applicable.Count(r => HasReceived(r, message));
        var status = applicable.Count == 0
            ? "Sent"
            : read == applicable.Count ? "Read" : received == applicable.Count ? "Delivered" : "Sent";
        return new Outcome(status, read, applicable.Count);
    }
}
