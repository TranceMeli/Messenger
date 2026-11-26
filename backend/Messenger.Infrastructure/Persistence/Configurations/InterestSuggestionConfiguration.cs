using Messenger.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class InterestSuggestionConfiguration : IEntityTypeConfiguration<InterestSuggestion>
{
    public void Configure(EntityTypeBuilder<InterestSuggestion> e)
    {
        // Eine Person kann dasselbe Interesse nur einmal vorschlagen: Der Schlüssel verhindert, dass sie die Schwelle allein erreicht.
        e.HasKey(s => new { s.InterestId, s.UserId });
        e.HasIndex(s => s.UserId);

        e.HasOne(s => s.Interest).WithMany().HasForeignKey(s => s.InterestId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
