namespace Messenger.Domain.Matching;

/// <summary>Ergebnis einer Bewertung „Nutzer passt zu Gruppe“. Die Gründe machen die Zuordnung nachvollziehbar (Prompt 4.4).</summary>
public class MatchingResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid GroupId { get; set; }
    public MatchingMode Mode { get; set; }

    /// <summary>Gewichtete Passung von 0 bis 1.</summary>
    public double Score { get; set; }

    public List<MatchReason> Reasons { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}
