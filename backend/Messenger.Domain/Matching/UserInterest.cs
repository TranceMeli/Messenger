namespace Messenger.Domain.Matching;

public class UserInterest
{
    public Guid UserId { get; set; }
    public int InterestId { get; set; }
    public DateTime CreatedAt { get; set; }

    public Interest? Interest { get; set; }
}
