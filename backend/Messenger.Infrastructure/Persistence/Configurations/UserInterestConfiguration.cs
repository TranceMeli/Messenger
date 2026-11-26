using Messenger.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class UserInterestConfiguration : IEntityTypeConfiguration<UserInterest>
{
    public void Configure(EntityTypeBuilder<UserInterest> e)
    {
        e.HasKey(u => new { u.UserId, u.InterestId });
        // Der Matching-Job fragt „alle Nutzer mit Interesse X“ ab.
        e.HasIndex(u => u.InterestId);

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(u => u.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne(u => u.Interest).WithMany().HasForeignKey(u => u.InterestId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
