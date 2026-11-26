namespace Messenger.Domain.Matching;

/// <summary>
/// Eine Person, die ein (noch ausstehendes) Interesse vorgeschlagen hat. Sobald genug verschiedene Personen
/// dasselbe vorgeschlagen haben, wird das Interesse freigegeben (ADR-006).
/// </summary>
public class InterestSuggestion
{
    public int InterestId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; }

    public Interest? Interest { get; set; }
}
