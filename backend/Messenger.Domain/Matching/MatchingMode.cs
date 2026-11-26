namespace Messenger.Domain.Matching;

/// <summary>Die fünf Matching-Modi aus dem Produktkonzept (Abschnitt 4.1). Jeder Modus bringt eigene Gewichte mit.</summary>
public enum MatchingMode
{
    /// <summary>Interessen und Ziele zählen gemeinsam (Vorgabe).</summary>
    Combined = 0,

    InterestsOnly = 1,
    GoalsOnly = 2,

    /// <summary>Unterschiedliche Stärken, aber mit ausreichend gemeinsamen Anknüpfungspunkten.</summary>
    Complementary = 3,

    /// <summary>Menschen, die man nicht selbst gesucht hätte, mit gemeinsamer thematischer Grundlage.</summary>
    Discovery = 4,
}
