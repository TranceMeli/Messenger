using Messenger.Domain.Messaging;

namespace Messenger.Domain.Safety;

/// <summary>
/// Meldung eines Mitglieds gegen ein anderes Mitglied einer Gruppe. Sichtbar ist sie nur für Moderatoren und Admins
/// dieser Gruppe. Die gemeldete Person erfährt weder, wer gemeldet hat, noch den Wortlaut.
/// </summary>
public class UserReport
{
    public const int DetailsMaxLength = 500;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReporterId { get; set; }
    public Guid ReportedUserId { get; set; }

    /// <summary>Die Gruppe, in der es passiert ist. Sie bestimmt, wer die Meldung bearbeiten darf.</summary>
    public Guid GroupId { get; set; }

    /// <summary>
    /// Die gemeldete Nachricht, falls die Meldung von einer Nachricht ausging. Der Text wird zum Meldezeitpunkt kopiert,
    /// damit Bearbeiten und Löschen der Nachricht die Beweislage nicht verändern.
    /// </summary>
    public Guid? MessageId { get; set; }

    public string? MessageText { get; set; }
    public DateTime? MessageSentAt { get; set; }

    /// <summary>Woher die Nachricht stammt. Private Nachrichten teilt die meldende Person bewusst mit der Moderation der gemeinsamen Gruppe.</summary>
    public ConversationType? MessageSource { get; set; }

    public ReportReason Reason { get; set; }
    public string? Details { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Open;
    public DateTime CreatedAt { get; set; }
}
