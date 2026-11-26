namespace Messenger.Domain.Matching;

/// <summary>Gesprächs- oder Aktivitätsziel, z. B. „Gemeinsame Projekte“. Feste Liste aus dem Produktkonzept.</summary>
public class ConversationGoal
{
    public const int NameMaxLength = 80;

    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}
