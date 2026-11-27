namespace Messenger.Domain.Messaging;

public class Message
{
    public const int BodyMaxLength = 4000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid SenderId { get; set; }

    /// <summary>Fortlaufende Nummer innerhalb der Unterhaltung, ohne Lücken, beginnend bei 1.</summary>
    public long Seq { get; set; }

    /// <summary>
    /// Vom Client vergebene ID. Dieselbe ID desselben Absenders ergibt nie eine zweite Nachricht, auch wenn der Client
    /// nach einem Verbindungsabbruch erneut sendet.
    /// </summary>
    public Guid ClientMessageId { get; set; }

    public string Body { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    /// <summary>Gesetzt, wenn der Absender den Text nachträglich geändert hat (nur innerhalb des Bearbeitungsfensters).</summary>
    public DateTime? EditedAt { get; set; }

    /// <summary>
    /// Gesetzt, wenn die Nachricht für alle gelöscht wurde. Der Text ist dann leer: Er wird wirklich entfernt, nicht nur
    /// ausgeblendet. Die Nummer und der Platzhalter bleiben, damit der Verlauf keine Lücke bekommt und Antworten ihren Bezug behalten.
    /// </summary>
    public DateTime? DeletedAt { get; set; }

    /// <summary>Wer gelöscht hat: der Absender selbst oder ein Moderator. Das ist zugleich das Protokoll der Löschung.</summary>
    public Guid? DeletedById { get; set; }

    /// <summary>Die Nachricht, auf die diese antwortet. Immer aus derselben Unterhaltung.</summary>
    public Guid? ReplyToMessageId { get; set; }

    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Wurde von jemand anderem als dem Absender gelöscht (Moderation).</summary>
    public bool DeletedByModeration => DeletedById is { } by && by != SenderId;

    public Conversation? Conversation { get; set; }
}
