using Messenger.Domain.Groups;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class GroupJoinHistoryConfiguration : IEntityTypeConfiguration<GroupJoinHistory>
{
    public void Configure(EntityTypeBuilder<GroupJoinHistory> e)
    {
        e.ToTable("GroupJoinHistory");
        e.HasKey(h => h.Id);
        e.Property(h => h.Event).HasConversion<string>().HasMaxLength(20);
        // Die Engine prüft „hat dieser Nutzer diese Gruppe verlassen?“.
        e.HasIndex(h => new { h.UserId, h.GroupId });

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(h => h.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Group>().WithMany().HasForeignKey(h => h.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
