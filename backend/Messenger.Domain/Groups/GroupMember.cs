namespace Messenger.Domain.Groups;

/// <summary>
/// Mitgliedschaft in einer Gruppe. Austritte löschen nichts, sondern setzen Status und Austrittsdatum,
/// damit die Historie nachvollziehbar bleibt (Prompt 5.2).
/// </summary>
public class GroupMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GroupId { get; set; }
    public Guid UserId { get; set; }
    public GroupRole Role { get; set; } = GroupRole.Member;
    public GroupMemberStatus Status { get; set; } = GroupMemberStatus.Active;
    public bool IsMuted { get; set; }
    public DateTime JoinedAt { get; set; }
    public DateTime? LeftAt { get; set; }

    public Group? Group { get; set; }
}
