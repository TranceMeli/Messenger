namespace Messenger.Domain.Groups;

/// <summary>Protokoll, dass die Engine einen Nutzer einer Gruppe zugeordnet hat, samt dem zugehörigen Bewertungsergebnis.</summary>
public class GroupAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid GroupId { get; set; }
    public Guid MatchingResultId { get; set; }
    public DateTime AssignedAt { get; set; }
}
