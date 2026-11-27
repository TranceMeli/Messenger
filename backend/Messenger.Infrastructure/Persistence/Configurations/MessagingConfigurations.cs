using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> e)
    {
        e.ToTable("Conversations", t =>
        {
            // Entweder Gruppenchat (nur GroupId) oder privat (zwei verschiedene, sortierte Personen). Nichts dazwischen.
            t.HasCheckConstraint(
                "CK_Conversations_Shape",
                "(\"Type\" = 'Group' AND \"GroupId\" IS NOT NULL AND \"UserAId\" IS NULL AND \"UserBId\" IS NULL) OR " +
                "(\"Type\" = 'Direct' AND \"GroupId\" IS NULL AND \"UserAId\" IS NOT NULL AND \"UserBId\" IS NOT NULL AND \"UserAId\" < \"UserBId\")");
        });
        e.HasKey(c => c.Id);
        e.Property(c => c.Type).HasConversion<string>().HasMaxLength(10);

        // Genau ein Gruppenchat pro Gruppe und genau eine private Unterhaltung pro Paar.
        e.HasIndex(c => c.GroupId).IsUnique().HasFilter("\"GroupId\" IS NOT NULL");
        e.HasIndex(c => new { c.UserAId, c.UserBId }).IsUnique().HasFilter("\"UserAId\" IS NOT NULL");
        e.HasIndex(c => c.UserBId);

        e.HasOne<Group>().WithMany().HasForeignKey(c => c.GroupId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.UserAId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.UserBId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.InitiatorId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class ConversationMemberConfiguration : IEntityTypeConfiguration<ConversationMember>
{
    public void Configure(EntityTypeBuilder<ConversationMember> e)
    {
        e.ToTable("ConversationMembers");
        e.HasKey(m => m.Id);
        e.HasIndex(m => new { m.ConversationId, m.UserId }).IsUnique();
        e.HasIndex(m => m.UserId);

        e.HasOne(m => m.Conversation).WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> e)
    {
        e.ToTable("Messages");
        e.HasKey(m => m.Id);
        e.Property(m => m.Body).HasMaxLength(Message.BodyMaxLength).IsRequired();

        // Nummer pro Unterhaltung eindeutig (lückenlose Reihenfolge) und Wiederholung desselben Absenders wirkungslos.
        e.HasIndex(m => new { m.ConversationId, m.Seq }).IsUnique();
        e.HasIndex(m => new { m.SenderId, m.ClientMessageId }).IsUnique();

        e.HasOne(m => m.Conversation).WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        // Nachrichten bleiben auch ohne Absender-Konto Teil des Verlaufs der anderen.
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Restrict);
        // Antworten verweisen auf eine frühere Nachricht. Fällt diese je weg, bleibt die Antwort ohne Zitat bestehen.
        e.HasOne<Message>().WithMany().HasForeignKey(m => m.ReplyToMessageId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class MessageReactionConfiguration : IEntityTypeConfiguration<MessageReaction>
{
    public void Configure(EntityTypeBuilder<MessageReaction> e)
    {
        e.ToTable("MessageReactions");
        // Eine Person kann jedes Emoji nur einmal auf dieselbe Nachricht setzen.
        e.HasKey(r => new { r.MessageId, r.UserId, r.Emoji });
        e.Property(r => r.Emoji).HasMaxLength(Reactions.EmojiMaxLength).IsRequired();
        e.HasIndex(r => r.UserId);

        e.HasOne(r => r.Message).WithMany().HasForeignKey(r => r.MessageId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
