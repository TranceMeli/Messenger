using Messenger.Domain.Matching;

namespace Messenger.Domain.Groups;

public class Group
{
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 500;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public GroupTopic Topic { get; set; }

    /// <summary>Modus, in dem die Gruppe gebildet wurde. Bestimmt, wie neue Mitglieder dazu bewertet werden.</summary>
    public MatchingMode Mode { get; set; }

    /// <summary>Richtwert für die Größe, keine harte Grenze. Eine Gruppe darf bis <c>MaxMemberFactor</c> mal so groß werden.</summary>
    public int TargetSize { get; set; }

    public GroupStatus Status { get; set; } = GroupStatus.Active;
    public DateTime CreatedAt { get; set; }
    public DateTime LastActivityAt { get; set; }

    public List<GroupInterest> Interests { get; set; } = [];
    public List<GroupMember> Members { get; set; } = [];
}
