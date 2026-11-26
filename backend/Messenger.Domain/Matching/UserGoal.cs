namespace Messenger.Domain.Matching;

public class UserGoal
{
    public Guid UserId { get; set; }
    public int GoalId { get; set; }
    public DateTime CreatedAt { get; set; }

    public ConversationGoal? Goal { get; set; }
}
