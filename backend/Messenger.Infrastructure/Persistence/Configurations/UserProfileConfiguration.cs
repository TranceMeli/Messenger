using Messenger.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> e)
    {
        e.HasKey(p => p.UserId);
        e.Property(p => p.DisplayName).HasMaxLength(UserProfile.DisplayNameMaxLength).IsRequired();
        e.Property(p => p.Bio).HasMaxLength(UserProfile.BioMaxLength);
        e.Property(p => p.AvatarUrl).HasMaxLength(500);
        e.Property(p => p.Language).HasMaxLength(10).IsRequired();
        e.Property(p => p.TimeZone).HasMaxLength(64).IsRequired();
        e.HasOne<ApplicationUser>().WithOne().HasForeignKey<UserProfile>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
