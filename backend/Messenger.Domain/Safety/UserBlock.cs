namespace Messenger.Domain.Safety;

/// <summary>
/// Ein Nutzer blockiert einen anderen. Das Matching bringt die beiden nie in dieselbe Gruppe (in keiner Richtung).
/// Bestehende gemeinsame Gruppen bleiben bestehen: Wer sie meiden will, verlässt sie selbst.
/// </summary>
public class UserBlock
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BlockerId { get; set; }
    public Guid BlockedUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}
