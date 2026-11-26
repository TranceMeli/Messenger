namespace Messenger.Infrastructure.Matching;

/// <summary>Einstellungen des Matching-Hintergrundjobs. Gebunden an den Abschnitt „Matching“ der Konfiguration (ADR-003).</summary>
public sealed class MatchingJobOptions
{
    /// <summary>Abstand zwischen zwei Läufen in Sekunden. Der erste Lauf findet direkt nach dem Start statt.</summary>
    public int RunIntervalSeconds { get; set; } = 60;

    /// <summary>Schaltet den Job ab. Die Integrationstests rufen den Lauf direkt auf und lassen die Zeitschaltung aus.</summary>
    public bool JobEnabled { get; set; } = true;
}
