using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class GroupAssignmentConfiguration : IEntityTypeConfiguration<GroupAssignment>
{
    public void Configure(EntityTypeBuilder<GroupAssignment> e)
    {
        e.HasKey(a => a.Id);
        e.HasIndex(a => new { a.UserId, a.AssignedAt });

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Group>().WithMany().HasForeignKey(a => a.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
        // Ein Ergebnis darf nicht verschwinden, solange eine Zuordnung darauf verweist.
        e.HasOne<MatchingResult>().WithMany().HasForeignKey(a => a.MatchingResultId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
