using Messenger.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class MatchingPreferenceConfiguration : IEntityTypeConfiguration<MatchingPreference>
{
    public void Configure(EntityTypeBuilder<MatchingPreference> e)
    {
        e.HasKey(p => p.UserId);
        e.Property(p => p.Mode).HasConversion<string>().HasMaxLength(20);
        e.Property(p => p.GroupSize).HasConversion<string>().HasMaxLength(20);
        e.Property(p => p.Openness).HasConversion<string>().HasMaxLength(20);
        e.Property(p => p.Intensity).HasConversion<string>().HasMaxLength(20);
        // Flags lassen sich als Zahl am einfachsten speichern und abfragen.
        e.Property(p => p.ActivityTimes).HasConversion<int>();

        // Der Pool besteht aus Nutzern mit abgeschlossenem Onboarding, die neue Zuordnungen erlauben.
        e.HasIndex(p => new { p.AllowAssignments, p.OnboardingCompletedAt });

        e.HasOne<ApplicationUser>().WithOne().HasForeignKey<MatchingPreference>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
