using Messenger.Domain.Groups;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> e)
    {
        e.HasKey(g => g.Id);
        e.Property(g => g.Name).HasMaxLength(Group.NameMaxLength).IsRequired();
        e.Property(g => g.Description).HasMaxLength(Group.DescriptionMaxLength);
        e.Property(g => g.Topic).HasConversion<string>().HasMaxLength(20);
        e.Property(g => g.Mode).HasConversion<string>().HasMaxLength(20);
        e.Property(g => g.Status).HasConversion<string>().HasMaxLength(20);
        e.HasIndex(g => g.Status);

        e.HasMany(g => g.Interests).WithOne().HasForeignKey(i => i.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasMany(g => g.Members).WithOne(m => m.Group).HasForeignKey(m => m.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
