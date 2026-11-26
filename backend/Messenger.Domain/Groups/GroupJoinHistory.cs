namespace Messenger.Domain.Groups;

/// <summary>
/// Ein Eintrag je Beitritt oder Austritt. Die Matching-Engine liest hier, welche Gruppen ein Nutzer verlassen hat,
/// und ordnet sie ihm nicht erneut zu. Das Verlassen gilt als Feedbacksignal, nicht als Fehlverhalten.
/// </summary>
public class GroupJoinHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid GroupId { get; set; }
    public GroupJoinEvent Event { get; set; }
    public DateTime OccurredAt { get; set; }
}
