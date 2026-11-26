namespace Messenger.Domain.Safety;

public enum ModerationActionType
{
    /// <summary>Verwarnung. Die gemeldete Person sieht einen Hinweis, bleibt aber in der Gruppe.</summary>
    Warning,

    /// <summary>Entfernung aus der Gruppe. Die Gruppe wird der Person nie wieder automatisch zugeordnet.</summary>
    Removal,

    /// <summary>Die Meldung wurde geprüft und abgewiesen. Die gemeldete Person erfährt davon nichts.</summary>
    Dismissal,
}

/// <summary>
/// Entscheidung zu einer Meldung. Zugleich das Protokoll: Jede Maßnahme bleibt mit Entscheidender, Ziel und Zeitpunkt
/// erhalten, auch wenn die Person später die Gruppe verlässt.
/// </summary>
public class ModerationAction
{
    public const int NoteMaxLength = 500;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReportId { get; set; }
    public Guid GroupId { get; set; }

    /// <summary>Wer entschieden hat.</summary>
    public Guid ModeratorId { get; set; }

    /// <summary>Gegen wen sich die Maßnahme richtet.</summary>
    public Guid TargetUserId { get; set; }

    public ModerationActionType Type { get; set; }

    /// <summary>Interne Notiz für die Moderation. Die betroffene Person bekommt sie nie zu sehen.</summary>
    public string? InternalNote { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Wann die betroffene Person den Hinweis zur Kenntnis genommen hat. Bei Maßnahmen ohne Hinweis
    /// (Abweisung, zusätzlich geschlossene Meldungen) gleich beim Anlegen gesetzt.
    /// </summary>
    public DateTime? AcknowledgedAt { get; set; }
}
