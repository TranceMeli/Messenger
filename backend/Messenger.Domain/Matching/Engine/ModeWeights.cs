namespace Messenger.Domain.Matching.Engine;

/// <summary>
/// Gewichte der Bewertungskriterien für einen Matching-Modus. Die Summe muss nicht 1 sein, die Engine normiert selbst.
/// Fehlt eine optionale Angabe (z. B. keine Ziele), entfällt das Kriterium und die übrigen Gewichte werden neu verteilt.
/// </summary>
public sealed record ModeWeights(
    double Interests,
    double Goals,
    double ActivityTimes,
    double GroupSize,
    double Intensity,
    double Diversity);
