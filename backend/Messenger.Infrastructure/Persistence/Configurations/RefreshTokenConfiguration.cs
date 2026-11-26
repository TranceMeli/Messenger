using Messenger.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> e)
    {
        e.HasKey(t => t.Id);
        e.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        e.HasIndex(t => t.TokenHash).IsUnique();
        e.HasIndex(t => t.DeviceId);
        e.HasOne<Device>().WithMany().HasForeignKey(t => t.DeviceId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
