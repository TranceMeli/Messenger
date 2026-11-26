namespace Messenger.Domain.Matching.Engine;

/// <summary>Bewertung der gesamten Zusammensetzung einer Gruppe (Prompt 4.3), nicht einzelner Paare.</summary>
/// <param name="Cohesion">Wie gut die Mitglieder inhaltlich zueinander passen.</param>
/// <param name="Diversity">Wie viele verschiedene Themenbereiche die Gruppe abdeckt.</param>
/// <param name="SizeFit">Wie nah die aktuelle Größe am Richtwert liegt.</param>
/// <param name="Overall">Gewichtete Gesamtwertung.</param>
/// <param name="SharedInterestIds">Interessen, die mindestens die Hälfte der Mitglieder teilt.</param>
public sealed record GroupAssessment(
    double Cohesion,
    double Diversity,
    double SizeFit,
    double Overall,
    IReadOnlyList<int> SharedInterestIds);
