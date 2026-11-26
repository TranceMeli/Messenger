using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class ConversationGoalConfiguration : IEntityTypeConfiguration<ConversationGoal>
{
    public void Configure(EntityTypeBuilder<ConversationGoal> e)
    {
        e.HasKey(g => g.Id);
        e.Property(g => g.Id).ValueGeneratedNever();
        e.Property(g => g.Key).HasMaxLength(60).IsRequired();
        e.Property(g => g.Name).HasMaxLength(ConversationGoal.NameMaxLength).IsRequired();
        e.Property(g => g.Description).HasMaxLength(200).IsRequired();
        e.HasIndex(g => g.Key).IsUnique();
        e.HasData(CatalogSeedData.Goals);
    }
}
