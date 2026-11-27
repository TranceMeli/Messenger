namespace Messenger.Domain.Messaging;

/// <summary>
/// Eine Reaktion einer Person auf eine Nachricht. Pro Person und Emoji gibt es höchstens eine, mehrere verschiedene
/// Emojis derselben Person sind möglich. Beim Löschen der Nachricht verschwinden die Reaktionen mit.
/// </summary>
public class MessageReaction
{
    public Guid MessageId { get; set; }
    public Guid UserId { get; set; }
    public string Emoji { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public Message? Message { get; set; }
}

/// <summary>Die feste Auswahl an Reaktionen (ADR-007). Eine Liste statt freier Eingabe hält die Oberfläche einfach und die Daten sauber.</summary>
public static class Reactions
{
    public static readonly IReadOnlyList<string> Allowed = ["👍", "❤️", "😂", "😮", "🙏", "🎉"];

    public const int EmojiMaxLength = 16;

    public static bool IsAllowed(string? emoji) => emoji is not null && Allowed.Contains(emoji);

    /// <summary>Position in der festen Auswahl, damit die Anzeige immer dieselbe Reihenfolge hat.</summary>
    public static int Order(string emoji) => Allowed.ToList().IndexOf(emoji) is var i and >= 0 ? i : int.MaxValue;
}
