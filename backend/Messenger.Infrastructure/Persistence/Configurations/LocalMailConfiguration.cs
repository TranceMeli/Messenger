using Messenger.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class LocalMailConfiguration : IEntityTypeConfiguration<LocalMail>
{
    public void Configure(EntityTypeBuilder<LocalMail> e)
    {
        e.HasKey(m => m.Id);
        e.Property(m => m.To).HasMaxLength(LocalMail.AddressMaxLength).IsRequired();
        e.Property(m => m.Subject).HasMaxLength(LocalMail.SubjectMaxLength).IsRequired();
        e.Property(m => m.Body).HasMaxLength(LocalMail.BodyMaxLength).IsRequired();
        e.Property(m => m.Kind).HasMaxLength(30).IsRequired();
        e.HasIndex(m => new { m.To, m.CreatedAt });
    }
}
