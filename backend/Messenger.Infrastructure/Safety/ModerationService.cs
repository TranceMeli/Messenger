using Messenger.Application.Common;
using Messenger.Application.Groups;
using Messenger.Application.Messaging;
using Messenger.Application.Safety;
using Messenger.Domain.Groups;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Groups;
using Messenger.Infrastructure.Matching;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Messenger.Infrastructure.Safety;

public sealed class ModerationService(
    AppDbContext db,
    IGroupAuthorizer authorizer,
    IChatEvents events,
    TimeProvider time,
    ILogger<ModerationService> logger) : IModerationService
{
    private static readonly Error NotFound = new(ErrorCode.NotFound, "Nicht gefunden.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result<IReadOnlyList<ReportDto>>> ListReportsAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.ViewReports, ct);
        if (!allowed.IsSuccess)
        {
            return allowed.Error!;
        }

        var actorRole = allowed.Value.Role;
        var rows = await (
                from r in db.UserReports.AsNoTracking()
                where r.GroupId == groupId
                join reporter in db.UserProfiles.AsNoTracking() on r.ReporterId equals reporter.UserId into reporters
                from reporter in reporters.DefaultIfEmpty()
                join reported in db.UserProfiles.AsNoTracking() on r.ReportedUserId equals reported.UserId into reportedProfiles
                from reported in reportedProfiles.DefaultIfEmpty()
                orderby r.CreatedAt descending
                select new
                {
                    r.Id, r.ReportedUserId, r.ReporterId, r.Reason, r.Details, r.Status, r.CreatedAt,
                    r.MessageText, r.MessageSentAt, r.MessageSource,
                    ReporterName = reporter == null ? null : reporter.DisplayName,
                    ReportedName = reported == null ? null : reported.DisplayName,
                })
            .Take(200)
            .ToListAsync(ct);

        var roles = await db.GroupMembers.AsNoTracking()
            .Where(m => m.GroupId == groupId && m.Status == GroupMemberStatus.Active)
            .ToDictionaryAsync(m => m.UserId, m => m.Role, ct);

        // Offene Meldungen zuerst, innerhalb davon die neuesten.
        return rows
            .OrderBy(r => r.Status == ReportStatus.Open ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .Select(r =>
            {
                GroupRole? reportedRole = roles.TryGetValue(r.ReportedUserId, out var role) ? role : null;
                var canAct = r.Status == ReportStatus.Open
                             && reportedRole is { } target
                             && r.ReporterId != userId
                             && r.ReportedUserId != userId
                             && GroupPermissions.CanActOn(actorRole, target);
                return new ReportDto(
                    r.Id, r.ReportedUserId, r.ReportedName ?? "Mitglied", reportedRole?.ToString(),
                    r.ReporterName ?? "Mitglied", r.Reason.ToString(), r.Details, r.Status.ToString(), r.CreatedAt, canAct,
                    r.MessageText, r.MessageSentAt, r.MessageSource?.ToString());
            })
            .ToList();
    }

    public async Task<bool> IsAppModeratorAsync(Guid userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsAppModerator, ct);

    public async Task<Result<IReadOnlyList<AppReportDto>>> ListAppReportsAsync(Guid userId, CancellationToken ct)
    {
        if (!await IsAppModeratorAsync(userId, ct))
        {
            return NotFound;
        }

        // Eskaliert: Die gemeldete Person ist (noch) Admin der Gruppe. Entschiedene Meldungen gegen frühere Admins
        // bleiben sichtbar, solange die Rolle sich aus der Mitgliedschaft ergibt.
        var rows = await (
                from r in db.UserReports.AsNoTracking()
                join m in db.GroupMembers.AsNoTracking() on new { r.GroupId, UserId = r.ReportedUserId } equals new { m.GroupId, m.UserId }
                where m.Role == GroupRole.Admin && m.Status == GroupMemberStatus.Active
                join g in db.Groups.AsNoTracking() on r.GroupId equals g.Id
                join reporter in db.UserProfiles.AsNoTracking() on r.ReporterId equals reporter.UserId into reporters
                from reporter in reporters.DefaultIfEmpty()
                join reported in db.UserProfiles.AsNoTracking() on r.ReportedUserId equals reported.UserId into reportedProfiles
                from reported in reportedProfiles.DefaultIfEmpty()
                orderby r.CreatedAt descending
                select new
                {
                    r.Id, r.GroupId, GroupName = g.Name, r.ReportedUserId, r.ReporterId, r.Reason, r.Details, r.Status,
                    r.CreatedAt, r.MessageText, r.MessageSentAt, r.MessageSource,
                    ReporterName = reporter == null ? null : reporter.DisplayName,
                    ReportedName = reported == null ? null : reported.DisplayName,
                })
            .Take(200)
            .ToListAsync(ct);

        return rows
            .OrderBy(r => r.Status == ReportStatus.Open ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .Select(r => new AppReportDto(
                r.Id, r.GroupId, r.GroupName, r.ReportedUserId, r.ReportedName ?? "Mitglied", GroupRole.Admin.ToString(),
                r.ReporterName ?? "Mitglied", r.Reason.ToString(), r.Details, r.Status.ToString(), r.CreatedAt,
                r.Status == ReportStatus.Open && r.ReporterId != userId && r.ReportedUserId != userId,
                r.MessageText, r.MessageSentAt, r.MessageSource?.ToString()))
            .ToList();
    }

    public async Task<Result> DecideAppAsync(Guid userId, Guid reportId, ModerationDecision decision, string? note, CancellationToken ct)
    {
        await MatchingGate.Semaphore.WaitAsync(ct);
        try
        {
            if (!await IsAppModeratorAsync(userId, ct))
            {
                return Result.Failure(NotFound);
            }

            var report = await db.UserReports.SingleOrDefaultAsync(r => r.Id == reportId, ct);
            if (report is null)
            {
                return Result.Failure(NotFound);
            }

            var target = await db.GroupMembers.SingleOrDefaultAsync(
                m => m.GroupId == report.GroupId && m.UserId == report.ReportedUserId && m.Status == GroupMemberStatus.Active, ct);
            if (target is null || target.Role != GroupRole.Admin)
            {
                // Nicht (mehr) eskaliert: Das entscheidet die Gruppe selbst.
                return Result.Failure(NotFound);
            }

            if (report.Status != ReportStatus.Open)
            {
                return Result.Failure(new Error(ErrorCode.Conflict, "Diese Meldung ist bereits entschieden."));
            }

            if (report.ReporterId == userId || report.ReportedUserId == userId)
            {
                return Result.Failure(new Error(ErrorCode.Forbidden, "Bei dieser Meldung darfst du nicht entscheiden."));
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await ApplyAsync(userId, report, decision, note, ct);
            if (decision == ModerationDecision.Remove)
            {
                // Die Gruppe soll nie ohne Admin bleiben: Nachfolge wie beim Austritt (ADR-004).
                var remaining = await db.GroupMembers
                    .Where(m => m.GroupId == report.GroupId && m.Status == GroupMemberStatus.Active)
                    .ToListAsync(ct);
                if (remaining.Count == 0)
                {
                    (await db.Groups.SingleAsync(g => g.Id == report.GroupId, ct)).Status = GroupStatus.Archived;
                }
                else if (remaining.All(m => m.Role != GroupRole.Admin))
                {
                    GroupCommandService.NextAdmin(remaining).Role = GroupRole.Admin;
                }

                await db.SaveChangesAsync(ct);
            }

            await transaction.CommitAsync(ct);
            if (decision == ModerationDecision.Remove)
            {
                await events.GroupMemberLeftAsync(report.GroupId, report.ReportedUserId, ct);
            }

            logger.LogInformation(
                "App-Moderation: {Decision} zu Meldung {ReportId} in Gruppe {GroupId} durch {ModeratorId} gegen {TargetId}.",
                decision, reportId, report.GroupId, userId, report.ReportedUserId);
            return Result.Success();
        }
        finally
        {
            MatchingGate.Semaphore.Release();
        }
    }

    public async Task<Result> DecideAsync(
        Guid userId, Guid groupId, Guid reportId, ModerationDecision decision, string? note, CancellationToken ct)
    {
        // Entfernen ändert die Zusammensetzung einer Gruppe. Deshalb dieselbe Sperre wie Austritt und Matching-Lauf.
        await MatchingGate.Semaphore.WaitAsync(ct);
        try
        {
            var allowed = await authorizer.RequireAsync(userId, groupId, GroupPermission.ResolveReports, ct);
            if (!allowed.IsSuccess)
            {
                return Result.Failure(allowed.Error!);
            }

            var report = await db.UserReports.SingleOrDefaultAsync(r => r.Id == reportId && r.GroupId == groupId, ct);
            if (report is null)
            {
                return Result.Failure(NotFound);
            }

            if (report.Status != ReportStatus.Open)
            {
                return Result.Failure(new Error(ErrorCode.Conflict, "Diese Meldung ist bereits entschieden."));
            }

            // Wer selbst beteiligt ist, entscheidet nicht mit: weder die meldende noch die gemeldete Person.
            if (report.ReporterId == userId || report.ReportedUserId == userId)
            {
                return Result.Failure(new Error(ErrorCode.Forbidden, "Bei dieser Meldung darfst du nicht entscheiden."));
            }

            if (decision != ModerationDecision.Dismiss)
            {
                var onTarget = await authorizer.RequireOnMemberAsync(
                    userId, groupId, report.ReportedUserId, GroupPermission.RemoveMembers, ct);
                if (!onTarget.IsSuccess)
                {
                    return onTarget.Error!.Code == ErrorCode.NotFound
                        ? Result.Failure(new Error(ErrorCode.Conflict,
                            "Die Person ist nicht mehr in der Gruppe. Du kannst die Meldung abweisen."))
                        : Result.Failure(onTarget.Error);
                }
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await ApplyAsync(userId, report, decision, note, ct);
            await transaction.CommitAsync(ct);
            if (decision == ModerationDecision.Remove)
            {
                await events.GroupMemberLeftAsync(report.GroupId, report.ReportedUserId, ct);
            }

            logger.LogInformation(
                "Moderation: {Decision} zu Meldung {ReportId} in Gruppe {GroupId} durch {ModeratorId} gegen {TargetId}.",
                decision, reportId, groupId, userId, report.ReportedUserId);
            return Result.Success();
        }
        finally
        {
            MatchingGate.Semaphore.Release();
        }
    }

    private async Task ApplyAsync(Guid moderatorId, UserReport report, ModerationDecision decision, string? note, CancellationToken ct)
    {
        var now = Now;
        var type = decision switch
        {
            ModerationDecision.Warn => ModerationActionType.Warning,
            ModerationDecision.Remove => ModerationActionType.Removal,
            _ => ModerationActionType.Dismissal,
        };

        db.ModerationActions.Add(NewAction(report, moderatorId, type, note, now,
            // Nur Verwarnung und Entfernung sind ein Hinweis für die betroffene Person.
            acknowledged: type == ModerationActionType.Dismissal));
        report.Status = ReportStatus.Closed;

        if (decision == ModerationDecision.Remove)
        {
            var member = await db.GroupMembers.SingleAsync(
                m => m.GroupId == report.GroupId && m.UserId == report.ReportedUserId && m.Status == GroupMemberStatus.Active, ct);
            member.Status = GroupMemberStatus.Removed;
            member.LeftAt = now;
            db.GroupJoinHistory.Add(new GroupJoinHistory
            {
                UserId = report.ReportedUserId,
                GroupId = report.GroupId,
                Event = GroupJoinEvent.Removed,
                OccurredAt = now,
            });
            (await db.Groups.SingleAsync(g => g.Id == report.GroupId, ct)).LastActivityAt = now;

            // Weitere offene Meldungen gegen dieselbe Person in dieser Gruppe sind damit erledigt. Einen zweiten Hinweis gibt es nicht.
            var others = await db.UserReports
                .Where(r => r.GroupId == report.GroupId && r.ReportedUserId == report.ReportedUserId
                            && r.Status == ReportStatus.Open && r.Id != report.Id)
                .ToListAsync(ct);
            foreach (var other in others)
            {
                other.Status = ReportStatus.Closed;
                db.ModerationActions.Add(NewAction(other, moderatorId, ModerationActionType.Removal, note, now, acknowledged: true));
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static ModerationAction NewAction(
        UserReport report, Guid moderatorId, ModerationActionType type, string? note, DateTime now, bool acknowledged) =>
        new()
        {
            ReportId = report.Id,
            GroupId = report.GroupId,
            ModeratorId = moderatorId,
            TargetUserId = report.ReportedUserId,
            Type = type,
            InternalNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = now,
            AcknowledgedAt = acknowledged ? now : null,
        };

    public async Task<IReadOnlyList<ModerationNoticeDto>> ListNoticesAsync(Guid userId, CancellationToken ct)
    {
        var rows = await (
                from a in db.ModerationActions.AsNoTracking()
                where a.TargetUserId == userId && a.AcknowledgedAt == null
                join g in db.Groups.AsNoTracking() on a.GroupId equals g.Id
                orderby a.CreatedAt descending
                select new { a.Id, a.Type, g.Name, a.CreatedAt })
            .ToListAsync(ct);
        return rows.Select(r => new ModerationNoticeDto(r.Id, r.Type.ToString(), r.Name, r.CreatedAt)).ToList();
    }

    public async Task<Result> AcknowledgeNoticeAsync(Guid userId, Guid noticeId, CancellationToken ct)
    {
        var action = await db.ModerationActions.SingleOrDefaultAsync(a => a.Id == noticeId && a.TargetUserId == userId, ct);
        if (action is null)
        {
            return Result.Failure(NotFound);
        }

        action.AcknowledgedAt ??= Now;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
