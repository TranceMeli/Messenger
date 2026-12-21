using FluentValidation;
using Messenger.Application.Common;
using Messenger.Domain.Safety;

namespace Messenger.Application.Safety;

/// <param name="CanAct">Ob der Anfragende gegen die gemeldete Person vorgehen darf (Rolle und Mitgliedschaft). Abweisen geht immer.</param>
/// <param name="MessageText">Bei Meldungen zu einer Nachricht: der Text, wie er zum Meldezeitpunkt war (Kopie).</param>
/// <param name="MessageSource">„Group“ oder „Direct“. Private Nachrichten teilt die meldende Person bewusst mit der Moderation.</param>
/// <param name="ReportedRole">Rolle der gemeldeten Person, oder <c>null</c>, wenn sie nicht mehr in der Gruppe ist.</param>
public sealed record ReportDto(
    Guid Id,
    Guid ReportedUserId,
    string ReportedName,
    string? ReportedRole,
    string ReporterName,
    string Reason,
    string? Details,
    string Status,
    DateTime CreatedAt,
    bool CanAct,
    string? MessageText = null,
    DateTime? MessageSentAt = null,
    string? MessageSource = null);

/// <summary>Eine Meldung in der Warteschlange der App-Moderation (ADR-010): wie <see cref="ReportDto"/>, dazu die Gruppe.</summary>
public sealed record AppReportDto(
    Guid Id,
    Guid GroupId,
    string GroupName,
    Guid ReportedUserId,
    string ReportedName,
    string? ReportedRole,
    string ReporterName,
    string Reason,
    string? Details,
    string Status,
    DateTime CreatedAt,
    bool CanAct,
    string? MessageText = null,
    DateTime? MessageSentAt = null,
    string? MessageSource = null);

/// <summary>Hinweis für die betroffene Person. Enthält bewusst weder Melder noch Text noch interne Notiz.</summary>
public sealed record ModerationNoticeDto(Guid Id, string Type, string GroupName, DateTime CreatedAt);

/// <param name="Action">„Warn“, „Remove“ oder „Dismiss“.</param>
public sealed record DecideReportRequest(string Action, string? Note);

public sealed class DecideReportRequestValidator : AbstractValidator<DecideReportRequest>
{
    public static readonly string[] Actions = ["Warn", "Remove", "Dismiss"];

    public DecideReportRequestValidator()
    {
        RuleFor(x => x.Action).Must(a => Actions.Contains(a)).WithMessage("Bitte wähle eine Entscheidung aus.");
        RuleFor(x => x.Note).MaximumLength(ModerationAction.NoteMaxLength);
    }
}

public enum ModerationDecision
{
    Warn,
    Remove,
    Dismiss,
}

/// <summary>Meldungen einer Gruppe ansehen und entscheiden, plus die Hinweise für betroffene Personen.</summary>
public interface IModerationService
{
    /// <summary>Meldungen der Gruppe, offene zuerst. Nur mit dem Recht <c>ViewReports</c>.</summary>
    Task<Result<IReadOnlyList<ReportDto>>> ListReportsAsync(Guid userId, Guid groupId, CancellationToken ct);

    /// <summary>
    /// Entscheidet eine offene Meldung. Verwarnen und Entfernen gehen nur gegen niedrigere Rollen. Wer selbst gemeldet
    /// hat oder gemeldet wurde, entscheidet nicht mit. Jede Entscheidung wird protokolliert.
    /// </summary>
    Task<Result> DecideAsync(
        Guid userId, Guid groupId, Guid reportId, ModerationDecision decision, string? note, CancellationToken ct);

    /// <summary>Ob die Person zum Moderationsteam der ganzen App gehört.</summary>
    Task<bool> IsAppModeratorAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Meldungen gegen Admins von Gruppen. Sie kann in der Gruppe niemand entscheiden, deshalb landen sie bei der
    /// App-Moderation. Offene zuerst. Nur für das Moderationsteam, für alle anderen <c>NotFound</c>.
    /// </summary>
    Task<Result<IReadOnlyList<AppReportDto>>> ListAppReportsAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Entscheidet eine Meldung als App-Moderation. Wer selbst beteiligt ist, entscheidet nicht mit. Wird ein Admin
    /// entfernt, rückt in der Gruppe die Nachfolge auf (wie beim Austritt).
    /// </summary>
    Task<Result> DecideAppAsync(Guid userId, Guid reportId, ModerationDecision decision, string? note, CancellationToken ct);

    /// <summary>Ungelesene Hinweise (Verwarnung, Entfernung) für den Nutzer.</summary>
    Task<IReadOnlyList<ModerationNoticeDto>> ListNoticesAsync(Guid userId, CancellationToken ct);

    /// <summary>Markiert einen Hinweis als gelesen. Fremde oder unbekannte Hinweise ergeben <c>NotFound</c>.</summary>
    Task<Result> AcknowledgeNoticeAsync(Guid userId, Guid noticeId, CancellationToken ct);
}
