using Messenger.Domain.Groups;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class GroupMemberConfiguration : IEntityTypeConfiguration<GroupMember>
{
    public void Configure(EntityTypeBuilder<GroupMember> e)
    {
        e.HasKey(m => m.Id);
        e.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
        e.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);

        // Ein Nutzer ist in einer Gruppe höchstens einmal aktiv. Frühere, beendete Mitgliedschaften bleiben als
        // Historie erhalten, deshalb gilt die Eindeutigkeit nur für aktive Zeilen (partieller Index).
        e.HasIndex(m => new { m.GroupId, m.UserId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Active'");
        e.HasIndex(m => new { m.UserId, m.Status });

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
