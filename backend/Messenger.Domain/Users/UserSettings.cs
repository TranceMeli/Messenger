namespace Messenger.Domain.Users;

/// <summary>
/// Persönliche Einstellungen eines Nutzers (Datenschutz). Die Zeile entsteht bei Bedarf: Wer nie etwas geändert hat,
/// hat keine, und es gelten die Vorgaben (alles an). Sie gehört nur dem Nutzer und wird nie an andere ausgeliefert.
/// </summary>
public class UserSettings
{
    public Guid UserId { get; set; }

    /// <summary>
    /// Andere sehen, dass der Nutzer ihre Nachrichten gelesen hat. Gilt in beide Richtungen: Wer sie abschaltet, sieht
    /// auch bei den eigenen Nachrichten nicht, wer gelesen hat.
    /// </summary>
    public bool SendReadReceipts { get; set; } = true;

    /// <summary>Andere sehen „schreibt …“. Auch das gilt in beide Richtungen.</summary>
    public bool SendTyping { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
