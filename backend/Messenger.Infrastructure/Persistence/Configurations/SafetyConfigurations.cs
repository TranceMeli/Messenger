using Messenger.Domain.Groups;
using Messenger.Domain.Safety;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class UserBlockConfiguration : IEntityTypeConfiguration<UserBlock>
{
    public void Configure(EntityTypeBuilder<UserBlock> e)
    {
        e.ToTable("UserBlocks");
        e.HasKey(b => b.Id);
        e.HasIndex(b => new { b.BlockerId, b.BlockedUserId }).IsUnique();
        // Das Matching liest die Blockliste in beide Richtungen.
        e.HasIndex(b => b.BlockedUserId);

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.BlockerId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.BlockedUserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class UserReportConfiguration : IEntityTypeConfiguration<UserReport>
{
    public void Configure(EntityTypeBuilder<UserReport> e)
    {
        e.ToTable("UserReports");
        e.HasKey(r => r.Id);
        e.Property(r => r.Reason).HasConversion<string>().HasMaxLength(30);
        e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        e.Property(r => r.Details).HasMaxLength(UserReport.DetailsMaxLength);
        e.Property(r => r.MessageText).HasMaxLength(Messenger.Domain.Messaging.Message.BodyMaxLength);
        e.Property(r => r.MessageSource).HasConversion<string>().HasMaxLength(10);

        // Eine offene Meldung pro Fall: Dieselbe Person meldet dieselbe Person in derselben Gruppe nicht mehrfach,
        // solange die erste nicht entschieden ist.
        e.HasIndex(r => new { r.ReporterId, r.ReportedUserId, r.GroupId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Open'");
        e.HasIndex(r => new { r.GroupId, r.Status });

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ReportedUserId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Group>().WithMany().HasForeignKey(r => r.GroupId).OnDelete(DeleteBehavior.Cascade);
    }
}
