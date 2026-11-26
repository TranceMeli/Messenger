using Messenger.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> e)
    {
        e.HasKey(d => d.Id);
        e.Property(d => d.Platform).HasConversion<string>().HasMaxLength(20);
        e.Property(d => d.DeviceIdentifier).HasMaxLength(100).IsRequired();
        e.Property(d => d.Name).HasMaxLength(80).IsRequired();
        e.Property(d => d.PushToken).HasMaxLength(500);
        e.Property(d => d.PublicKey).HasMaxLength(2000);
        e.Ignore(d => d.IsRevoked);
        e.Ignore(d => d.UsesCookieTransport);
        e.HasIndex(d => new { d.UserId, d.DeviceIdentifier });
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
