using Messenger.Domain.Groups;
using Messenger.Domain.Safety;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class ModerationActionConfiguration : IEntityTypeConfiguration<ModerationAction>
{
    public void Configure(EntityTypeBuilder<ModerationAction> e)
    {
        e.ToTable("ModerationActions");
        e.HasKey(a => a.Id);
        e.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);
        e.Property(a => a.InternalNote).HasMaxLength(ModerationAction.NoteMaxLength);

        // Hinweise für die betroffene Person: ungelesene zuerst.
        e.HasIndex(a => new { a.TargetUserId, a.AcknowledgedAt });
        e.HasIndex(a => a.ReportId);

        e.HasOne<UserReport>().WithMany().HasForeignKey(a => a.ReportId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Group>().WithMany().HasForeignKey(a => a.GroupId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.ModeratorId).OnDelete(DeleteBehavior.NoAction);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.TargetUserId).OnDelete(DeleteBehavior.Cascade);
    }
}
