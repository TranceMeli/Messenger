namespace Messenger.Domain.Matching.Engine;

/// <summary>
/// Konfigurierbare Werte der Matching-Engine (Prompt 4.2: „Gewichtungen müssen konfigurierbar sein“).
/// Die Vorgaben stammen aus dem Produktkonzept und ADR-003. Die Infrastruktur bindet sie später an die Konfiguration.
/// </summary>
public sealed class MatchingOptions
{
    /// <summary>Ab wie vielen passenden Nutzern eine neue Gruppe entsteht (ADR-003).</summary>
    public int MinGroupSize { get; set; } = 4;

    /// <summary>
    /// Eine Gruppe mit weniger aktiven Mitgliedern gilt als „sucht Mitglieder“ und wird beim Matching vor allen
    /// anderen aufgefüllt (ADR-004). Sie bleibt trotzdem bestehen, es wird nichts aufgelöst (Prompt 2.4).
    /// </summary>
    public int MinActiveMembers { get; set; } = 3;

    /// <summary>Mindestangabe an Interessen. Entspricht <c>MatchingPolicy.MinInterests</c> der Application-Schicht.</summary>
    public int MinInterests { get; set; } = 3;

    /// <summary>Darunter wird ein Nutzer einer Gruppe nicht zugeordnet.</summary>
    public double MinAssignmentScore { get; set; } = 0.35;

    /// <summary>Darunter gilt eine vorgeschlagene neue Gruppe als zu lose und entsteht nicht.</summary>
    public double MinGroupCohesion { get; set; } = 0.30;

    /// <summary>
    /// Eine Gruppe nimmt neue Mitglieder nur bis zu diesem Vielfachen ihres Größenrichtwerts auf.
    /// Der Richtwert ist keine harte Grenze (Prompt 2.3), unbegrenztes Wachstum soll aber auch nicht möglich sein.
    /// </summary>
    public double MaxMemberFactor { get; set; } = 1.5;

    /// <summary>Ein Interesse oder Ziel gilt als „gemeinsam“, wenn mindestens dieser Anteil der Gruppe es teilt.</summary>
    public double SharedThreshold { get; set; } = 0.5;

    /// <summary>
    /// Wer sehr viele Interessen wählt, soll nicht schlechter abschneiden. Die Passung wird daher höchstens auf
    /// diese Zahl bezogen.
    /// </summary>
    public int InterestNormalizationCap { get; set; } = 5;

    /// <summary>Komplementäres und Entdeckungs-Matching brauchen mindestens diese gemeinsame Basis (Prompt 4.1 D und E).</summary>
    public double MinSharedBase { get; set; } = 0.15;

    /// <summary>Größte Gruppe, die noch als „klein“ gilt (Richtwert 3–5).</summary>
    public int SmallGroupMax { get; set; } = 5;

    /// <summary>Größte Gruppe, die noch als „mittel“ gilt (Richtwert 5–10). Darüber gilt sie als groß.</summary>
    public int MediumGroupMax { get; set; } = 10;

    /// <summary>Zielgrößen, wenn eine neue Gruppe gebildet wird (Mitte des jeweiligen Richtwerts).</summary>
    public int SmallTargetSize { get; set; } = 4;

    public int MediumTargetSize { get; set; } = 8;
    public int LargeTargetSize { get; set; } = 15;

    /// <summary>Gewichtung der Gruppenbewertung (Zusammenhalt, Vielfalt, Größe).</summary>
    public double CohesionWeight { get; set; } = 0.70;

    public double DiversityWeight { get; set; } = 0.15;
    public double SizeFitWeight { get; set; } = 0.15;

    /// <summary>Wie stark die Offenheit des Nutzers das Gewicht der Vielfalt verändert.</summary>
    public Dictionary<OpennessLevel, double> OpennessFactors { get; set; } = new()
    {
        [OpennessLevel.Low] = 0.5,
        [OpennessLevel.Medium] = 1.0,
        [OpennessLevel.High] = 1.5,
    };

    public Dictionary<MatchingMode, ModeWeights> Weights { get; set; } = new()
    {
        // Reihenfolge: Interessen, Ziele, Zeiten, Größe, Intensität, Vielfalt. Jede Zeile summiert sich zu 1.
        [MatchingMode.Combined] = new(0.45, 0.30, 0.10, 0.10, 0.05, 0.00),
        [MatchingMode.InterestsOnly] = new(0.70, 0.00, 0.10, 0.15, 0.05, 0.00),
        [MatchingMode.GoalsOnly] = new(0.10, 0.65, 0.10, 0.10, 0.05, 0.00),
        [MatchingMode.Complementary] = new(0.30, 0.20, 0.05, 0.10, 0.05, 0.30),
        [MatchingMode.Discovery] = new(0.30, 0.20, 0.05, 0.10, 0.10, 0.25),
    };
}
