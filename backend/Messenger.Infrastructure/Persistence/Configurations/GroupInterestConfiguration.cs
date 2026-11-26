using Messenger.Domain.Groups;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class GroupInterestConfiguration : IEntityTypeConfiguration<GroupInterest>
{
    public void Configure(EntityTypeBuilder<GroupInterest> e)
    {
        e.HasKey(i => new { i.GroupId, i.InterestId });
        e.HasIndex(i => i.InterestId);

        e.HasOne(i => i.Interest).WithMany().HasForeignKey(i => i.InterestId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
