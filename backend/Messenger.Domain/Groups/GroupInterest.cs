using Messenger.Domain.Matching;

namespace Messenger.Domain.Groups;

/// <summary>Interesse, das eine Gruppe prägt. Grundlage, um passende neue Mitglieder zu finden.</summary>
public class GroupInterest
{
    public Guid GroupId { get; set; }
    public int InterestId { get; set; }

    public Interest? Interest { get; set; }
}
