using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Messaging;
using Messenger.Application.Safety;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Safety;

public sealed class UserSafetyService(
    AppDbContext db, IGroupAuthorizer authorizer, IConversationAuthorizer conversations, IChatEvents events, TimeProvider time)
    : IUserSafetyService
{
    private static readonly Error TargetNotFound = new(ErrorCode.NotFound, "Diese Person wurde nicht gefunden.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<BlockedUserDto>> ListBlockedAsync(Guid userId, CancellationToken ct)
    {
        var rows = await (
                from b in db.UserBlocks.AsNoTracking()
                where b.BlockerId == userId
                join p in db.UserProfiles.AsNoTracking() on b.BlockedUserId equals p.UserId into profiles
                from p in profiles.DefaultIfEmpty()
                orderby b.CreatedAt descending
                select new { b.BlockedUserId, Name = p == null ? null : p.DisplayName, b.CreatedAt })
            .ToListAsync(ct);
        return rows.Select(r => new BlockedUserDto(r.BlockedUserId, r.Name ?? "Mitglied", r.CreatedAt)).ToList();
    }

    public async Task<Result> BlockAsync(Guid userId, Guid targetUserId, CancellationToken ct)
    {
        if (userId == targetUserId)
        {
            return Result.Failure(new Error(ErrorCode.Validation, "Du kannst dich nicht selbst blockieren."));
        }

        if (!await ShareActiveGroupAsync(userId, targetUserId, ct))
        {
            return Result.Failure(TargetNotFound);
        }

        if (!await db.UserBlocks.AnyAsync(b => b.BlockerId == userId && b.BlockedUserId == targetUserId, ct))
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = userId, BlockedUserId = targetUserId, CreatedAt = Now });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Zwei gleichzeitige Aufrufe: Die Blockade existiert jetzt, und genau das war gewollt.
                db.ChangeTracker.Clear();
            }
        }

        await events.BlockChangedAsync(userId, targetUserId, ct);
        return Result.Success();
    }

    public async Task<Result> UnblockAsync(Guid userId, Guid targetUserId, CancellationToken ct)
    {
        await db.UserBlocks
            .Where(b => b.BlockerId == userId && b.BlockedUserId == targetUserId)
            .ExecuteDeleteAsync(ct);
        await events.BlockChangedAsync(userId, targetUserId, ct);
        return Result.Success();
    }

    public Task<Result> ReportAsync(
        Guid userId, Guid groupId, Guid targetUserId, ReportReason reason, string? details, CancellationToken ct) =>
        ReportCoreAsync(userId, groupId, targetUserId, reason, details, null, ct);

    public async Task<Result> ReportMessageAsync(
        Guid userId, Guid conversationId, long seq, ReportReason reason, string? details, CancellationToken ct)
    {
        var access = await conversations.RequireReadAsync(userId, conversationId, ct);
        if (!access.IsSuccess)
        {
            return Result.Failure(access.Error!);
        }

        var message = await db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.Seq == seq, ct);
        // Was man nicht sehen darf (vor dem Beitritt), lässt sich auch nicht melden und sieht aus wie eine unbekannte Nachricht.
        if (message is null || (access.Value.VisibleFrom is { } from && message.CreatedAt < from))
        {
            return Result.Failure(new Error(ErrorCode.NotFound, "Nachricht nicht gefunden."));
        }

        if (message.SenderId == userId)
        {
            return Result.Failure(new Error(ErrorCode.Validation, "Du kannst deine eigene Nachricht nicht melden."));
        }

        // Von einer gelöschten Nachricht gibt es keinen Text mehr, den die Moderation beurteilen könnte.
        if (message.IsDeleted)
        {
            return Result.Failure(new Error(ErrorCode.Conflict, "Diese Nachricht wurde gelöscht und lässt sich nicht mehr melden."));
        }

        var groupId = access.Value.GroupId ?? await SharedGroupAsync(userId, message.SenderId, ct);
        if (groupId is null)
        {
            // Ohne gemeinsame Gruppe gibt es keine Moderation, die zuständig wäre.
            return Result.Failure(new Error(ErrorCode.Conflict,
                "Für diese Nachricht ist keine Moderation zuständig, weil ihr keine Gruppe mehr teilt. Du kannst die Person blockieren."));
        }

        // Die Moderation sieht den Text und den Namen der Datei. Die Datei selbst ist keine Kopie: Löscht der Absender die
        // Nachricht, ist sie weg (siehe messaging.md).
        var attachmentName = await db.MessageAttachments.AsNoTracking().Where(a => a.MessageId == message.Id)
            .Select(a => a.FileName).FirstOrDefaultAsync(ct);
        var reportedText = attachmentName is null
            ? message.Body
            : string.Join('\n', new[] { message.Body, $"[Anhang: {attachmentName}]" }.Where(t => t.Length > 0));
        var snapshot = new MessageSnapshot(message.Id, reportedText, message.CreatedAt, access.Value.Type);
        return await ReportCoreAsync(userId, groupId.Value, message.SenderId, reason, details, snapshot, ct);
    }

    private sealed record MessageSnapshot(Guid Id, string Text, DateTime SentAt, ConversationType Source);

    /// <summary>Eine gemeinsame aktive Gruppe, bei mehreren die alphabetisch erste (stabil und nachvollziehbar).</summary>
    private Task<Guid?> SharedGroupAsync(Guid userId, Guid otherId, CancellationToken ct) =>
        (from a in db.GroupMembers.AsNoTracking()
         join b in db.GroupMembers.AsNoTracking() on a.GroupId equals b.GroupId
         where a.UserId == userId && a.Status == GroupMemberStatus.Active
               && b.UserId == otherId && b.Status == GroupMemberStatus.Active
         orderby a.Group!.Name, a.GroupId
         select (Guid?)a.GroupId).FirstOrDefaultAsync(ct);

    private async Task<Result> ReportCoreAsync(
        Guid userId, Guid groupId, Guid targetUserId, ReportReason reason, string? details, MessageSnapshot? message, CancellationToken ct)
    {
        var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.ReportMember, ct);
        if (!allowed.IsSuccess)
        {
            return Result.Failure(allowed.Error!);
        }

        if (userId == targetUserId)
        {
            return Result.Failure(new Error(ErrorCode.Validation, "Du kannst dich nicht selbst melden."));
        }

        // Gemeldet werden kann nur, wer jetzt in dieser Gruppe ist. Für alles andere gilt dasselbe 404 wie für Fremde.
        var targetIsMember = await db.GroupMembers.AnyAsync(
            m => m.GroupId == groupId && m.UserId == targetUserId && m.Status == GroupMemberStatus.Active, ct);
        if (!targetIsMember)
        {
            return Result.Failure(TargetNotFound);
        }

        var alreadyOpen = await db.UserReports.AnyAsync(
            r => r.ReporterId == userId && r.ReportedUserId == targetUserId && r.GroupId == groupId
                 && r.Status == ReportStatus.Open, ct);
        if (alreadyOpen)
        {
            return Result.Failure(new Error(ErrorCode.Conflict, "Du hast diese Person bereits gemeldet. Die Meldung wird geprüft."));
        }

        db.UserReports.Add(new UserReport
        {
            ReporterId = userId,
            ReportedUserId = targetUserId,
            GroupId = groupId,
            Reason = reason,
            Details = string.IsNullOrWhiteSpace(details) ? null : details.Trim(),
            MessageId = message?.Id,
            MessageText = message?.Text,
            MessageSentAt = message?.SentAt,
            MessageSource = message?.Source,
            CreatedAt = Now,
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Der eindeutige Index hat eine gleichzeitige Doppelmeldung abgefangen.
            return Result.Failure(new Error(ErrorCode.Conflict, "Du hast diese Person bereits gemeldet. Die Meldung wird geprüft."));
        }

        return Result.Success();
    }

    private Task<bool> ShareActiveGroupAsync(Guid userId, Guid otherId, CancellationToken ct) =>
        (from a in db.GroupMembers
         join b in db.GroupMembers on a.GroupId equals b.GroupId
         where a.UserId == userId && a.Status == GroupMemberStatus.Active
               && b.UserId == otherId && b.Status == GroupMemberStatus.Active
         select a.Id).AnyAsync(ct);
}
