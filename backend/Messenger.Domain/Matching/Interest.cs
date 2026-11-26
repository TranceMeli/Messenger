namespace Messenger.Domain.Matching;

public class Interest
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }
    public int CategoryId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public InterestStatus Status { get; set; } = InterestStatus.Approved;

    /// <summary>Gesetzt bei Nutzervorschlägen, damit der Vorschlagende sein ausstehendes Interesse sieht.</summary>
    public Guid? SuggestedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public InterestCategory? Category { get; set; }
}
