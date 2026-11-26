namespace Messenger.Domain.Matching;

/// <summary>Oberbegriff für Interessen (z. B. „Kreativ“). Dient der Darstellung im Onboarding, nicht dem Scoring.</summary>
public class InterestCategory
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    /// <summary>Stabiler technischer Schlüssel (Slug). Bleibt gleich, auch wenn der Name sich ändert.</summary>
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    public List<Interest> Interests { get; set; } = [];
}
