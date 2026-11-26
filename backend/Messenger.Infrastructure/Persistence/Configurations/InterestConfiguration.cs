using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class InterestConfiguration : IEntityTypeConfiguration<Interest>
{
    public void Configure(EntityTypeBuilder<Interest> e)
    {
        e.HasKey(i => i.Id);
        // Katalogeinträge aus dem Seed haben feste IDs (1–15). Nutzervorschläge bekommen danach automatisch die nächste freie ID.
        e.Property(i => i.Id).ValueGeneratedOnAdd();
        e.Property(i => i.Key).HasMaxLength(80).IsRequired();
        e.Property(i => i.Name).HasMaxLength(Interest.NameMaxLength).IsRequired();
        e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        e.HasIndex(i => i.Key).IsUnique();
        e.HasIndex(i => new { i.CategoryId, i.Status });

        e.HasOne(i => i.Category).WithMany(c => c.Interests).HasForeignKey(i => i.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        // Ein gelöschtes Konto nimmt seine Vorschläge nicht mit, der Katalogeintrag bleibt bestehen.
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(i => i.SuggestedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        e.HasData(CatalogSeedData.Interests);
    }
}
