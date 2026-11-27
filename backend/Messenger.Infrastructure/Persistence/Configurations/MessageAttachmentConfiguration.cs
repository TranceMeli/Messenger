using Messenger.Domain.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class MessageAttachmentConfiguration : IEntityTypeConfiguration<MessageAttachment>
{
    public void Configure(EntityTypeBuilder<MessageAttachment> e)
    {
        e.ToTable("MessageAttachments");
        e.HasKey(a => a.Id);
        e.Property(a => a.FileName).HasMaxLength(MessageAttachment.FileNameMaxLength).IsRequired();
        e.Property(a => a.ContentType).HasMaxLength(120).IsRequired();
        e.Property(a => a.Kind).HasConversion<string>().HasMaxLength(10);
        e.Property(a => a.StorageKey).HasMaxLength(80).IsRequired();
        e.Property(a => a.ThumbnailKey).HasMaxLength(80);

        // Höchstens ein Anhang je Nachricht.
        e.HasIndex(a => a.MessageId).IsUnique();
        e.HasOne(a => a.Message).WithMany().HasForeignKey(a => a.MessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
