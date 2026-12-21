using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Messaging;
using Messenger.Domain.Safety;
using Messenger.Domain.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    // Identität und Geräte
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<LocalMail> LocalMails => Set<LocalMail>();

    // Matching
    public DbSet<InterestCategory> InterestCategories => Set<InterestCategory>();
    public DbSet<Interest> Interests => Set<Interest>();
    public DbSet<UserInterest> UserInterests => Set<UserInterest>();
    public DbSet<InterestSuggestion> InterestSuggestions => Set<InterestSuggestion>();
    public DbSet<ConversationGoal> ConversationGoals => Set<ConversationGoal>();
    public DbSet<UserGoal> UserGoals => Set<UserGoal>();
    public DbSet<MatchingPreference> MatchingPreferences => Set<MatchingPreference>();
    public DbSet<MatchingResult> MatchingResults => Set<MatchingResult>();

    // Gruppen
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupInterest> GroupInterests => Set<GroupInterest>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<GroupAssignment> GroupAssignments => Set<GroupAssignment>();
    public DbSet<GroupJoinHistory> GroupJoinHistory => Set<GroupJoinHistory>();

    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();

    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<UserReport> UserReports => Set<UserReport>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Jede Entität hat ihre Konfiguration in Persistence/Configurations.
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
