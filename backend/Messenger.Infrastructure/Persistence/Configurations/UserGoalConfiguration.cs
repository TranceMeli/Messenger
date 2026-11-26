using Messenger.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class UserGoalConfiguration : IEntityTypeConfiguration<UserGoal>
{
    public void Configure(EntityTypeBuilder<UserGoal> e)
    {
        e.HasKey(u => new { u.UserId, u.GoalId });
        e.HasIndex(u => u.GoalId);

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(u => u.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne(u => u.Goal).WithMany().HasForeignKey(u => u.GoalId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
