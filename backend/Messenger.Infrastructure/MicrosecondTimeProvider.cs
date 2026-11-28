namespace Messenger.Infrastructure;

/// <summary>
/// Die Systemuhr, auf Mikrosekunden gekürzt. PostgreSQL speichert Zeitstempel mit Mikrosekunden, .NET rechnet mit
/// 100 Nanosekunden. Ohne Kürzung wäre eine Zeit in der Antwort einer Anfrage um Bruchteile einer Mikrosekunde anders als
/// dieselbe Zeit, die später aus der Datenbank gelesen wird (zum Beispiel beim erneuten Senden mit derselben Kennung oder
/// beim Vergleichen von Zeiten). So sind beide immer gleich.
/// </summary>
public sealed class MicrosecondTimeProvider : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        var now = base.GetUtcNow();
        return now.AddTicks(-(now.Ticks % (TimeSpan.TicksPerMillisecond / 1000)));
    }
}
