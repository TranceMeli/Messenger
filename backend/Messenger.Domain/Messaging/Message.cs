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

    public Conversation? Conversation { get; set; }
}
