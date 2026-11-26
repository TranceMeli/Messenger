namespace Messenger.Domain.Matching;

/// <summary>Gewünschte Gruppengröße. Die konkreten Bereiche sind Richtwerte und in der Matching-Konfiguration änderbar.</summary>
public enum GroupSizePreference
{
    /// <summary>Etwa 3–5 Mitglieder.</summary>
    Small = 0,

    /// <summary>Etwa 5–10 Mitglieder.</summary>
    Medium = 1,

    /// <summary>Mehr als 10 Mitglieder.</summary>
    Large = 2,
}
