using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class InterestCategoryConfiguration : IEntityTypeConfiguration<InterestCategory>
{
    public void Configure(EntityTypeBuilder<InterestCategory> e)
    {
        e.HasKey(c => c.Id);
        e.Property(c => c.Id).ValueGeneratedNever();
        e.Property(c => c.Key).HasMaxLength(60).IsRequired();
        e.Property(c => c.Name).HasMaxLength(InterestCategory.NameMaxLength).IsRequired();
        e.HasIndex(c => c.Key).IsUnique();
        e.HasData(CatalogSeedData.Categories);
    }
}
