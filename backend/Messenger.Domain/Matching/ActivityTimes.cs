namespace Messenger.Domain.Matching;

/// <summary>Bevorzugte Aktivitätszeiten. Mehrfachauswahl, daher als Flags. <c>None</c> heißt: keine Vorgabe.</summary>
[Flags]
public enum ActivityTimes
{
    None = 0,
    Morning = 1,
    Afternoon = 2,
    Evening = 4,
    Weekend = 8,
}
