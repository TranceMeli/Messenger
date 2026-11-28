using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Persistence.Seeding;
using Messenger.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests;

/// <summary>Prüft das Datenmodell von Phase 3 gegen die echte PostgreSQL-Datenbank samt Migrationen.</summary>
public class MatchingPersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private AsyncServiceScope NewScope() => factory.Services.CreateAsyncScope();

    private static AppDbContext Db(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<AppDbContext>();

    private static async Task<Guid> AddUserAsync(AppDbContext db)
    {
        var user = new ApplicationUser { UserName = $"u{Guid.NewGuid():N}", Email = $"{Guid.NewGuid():N}@example.test" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<Guid> AddGroupAsync(AppDbContext db)
    {
        var group = new Group { Name = "Testgruppe", TargetSize = 4, CreatedAt = DateTime.UtcNow, LastActivityAt = DateTime.UtcNow };
        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return group.Id;
    }

    [Fact]
    public async Task Seeded_catalog_matches_the_seed_data()
    {
        await using var scope = NewScope();
        var db = Db(scope);

        Assert.Equal(CatalogSeedData.Categories.Count, await db.InterestCategories.CountAsync());
        Assert.Equal(CatalogSeedData.Goals.Count, await db.ConversationGoals.CountAsync());
        Assert.True(await db.Interests.CountAsync(i => i.Status == InterestStatus.Approved) >= CatalogSeedData.Interests.Count);
    }

    [Fact]
    public void Seed_keys_are_unique_and_every_interest_has_a_category()
    {
        var categoryIds = CatalogSeedData.Categories.Select(c => c.Id).ToHashSet();

        Assert.Equal(CatalogSeedData.Interests.Count, CatalogSeedData.Interests.Select(i => i.Key).Distinct().Count());
        Assert.Equal(CatalogSeedData.Goals.Count, CatalogSeedData.Goals.Select(g => g.Key).Distinct().Count());
        Assert.All(CatalogSeedData.Interests, i => Assert.Contains(i.CategoryId, categoryIds));
    }

    [Fact]
    public async Task An_interest_can_be_assigned_to_a_user_only_once()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        db.UserInterests.Add(new UserInterest { UserId = userId, InterestId = 1, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await using var second = NewScope();
        var db2 = Db(second);
        db2.UserInterests.Add(new UserInterest { UserId = userId, InterestId = 1, CreatedAt = DateTime.UtcNow });

        await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
    }

    [Fact]
    public async Task A_user_cannot_be_an_active_member_of_the_same_group_twice()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        var groupId = await AddGroupAsync(db);
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId, JoinedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await using var second = NewScope();
        var db2 = Db(second);
        db2.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId, JoinedAt = DateTime.UtcNow });

        await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
    }

    [Fact]
    public async Task A_user_can_rejoin_after_leaving_and_the_history_stays()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        var groupId = await AddGroupAsync(db);
        var now = DateTime.UtcNow;
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId, Status = GroupMemberStatus.Left, JoinedAt = now.AddDays(-2), LeftAt = now.AddDays(-1) });
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId, Status = GroupMemberStatus.Active, JoinedAt = now });
        await db.SaveChangesAsync();

        Assert.Equal(2, await db.GroupMembers.CountAsync(m => m.UserId == userId && m.GroupId == groupId));
    }

    [Fact]
    public async Task Two_different_users_can_be_active_in_the_same_group()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var groupId = await AddGroupAsync(db);
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = await AddUserAsync(db), JoinedAt = DateTime.UtcNow });
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = await AddUserAsync(db), JoinedAt = DateTime.UtcNow });

        await db.SaveChangesAsync();

        Assert.Equal(2, await db.GroupMembers.CountAsync(m => m.GroupId == groupId));
    }

    [Fact]
    public async Task Matching_preferences_start_with_the_documented_defaults()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        db.MatchingPreferences.Add(new MatchingPreference { UserId = userId, UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await using var read = NewScope();
        var stored = await Db(read).MatchingPreferences.AsNoTracking().SingleAsync(p => p.UserId == userId);

        Assert.Equal(MatchingMode.Combined, stored.Mode);
        Assert.Equal(GroupSizePreference.Medium, stored.GroupSize);
        Assert.Equal(OpennessLevel.Medium, stored.Openness);
        Assert.Equal(ConversationIntensity.Normal, stored.Intensity);
        Assert.Equal(ActivityTimes.None, stored.ActivityTimes);
        Assert.True(stored.AllowAssignments);
        Assert.Null(stored.OnboardingCompletedAt);
    }

    [Fact]
    public async Task Activity_times_are_stored_as_flags()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        db.MatchingPreferences.Add(new MatchingPreference
        {
            UserId = userId,
            ActivityTimes = ActivityTimes.Evening | ActivityTimes.Weekend,
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        await using var read = NewScope();
        var readDb = Db(read);
        var stored = await readDb.MatchingPreferences.AsNoTracking().SingleAsync(p => p.UserId == userId);
        var viaFlag = await readDb.MatchingPreferences.CountAsync(p => p.UserId == userId && (p.ActivityTimes & ActivityTimes.Weekend) != 0);

        Assert.Equal(ActivityTimes.Evening | ActivityTimes.Weekend, stored.ActivityTimes);
        Assert.Equal(1, viaFlag);
    }

    [Fact]
    public async Task Match_reasons_survive_a_round_trip()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        var groupId = await AddGroupAsync(db);
        var result = new MatchingResult
        {
            UserId = userId,
            GroupId = groupId,
            Mode = MatchingMode.Complementary,
            Score = 0.82,
            CreatedAt = DateTime.UtcNow,
            Reasons =
            [
                new MatchReason(MatchReasonCodes.SharedInterests, ["Gaming", "Zeichnen"]),
                new MatchReason(MatchReasonCodes.SharedGoals, ["Gemeinsame Projekte"]),
            ],
        };
        db.MatchingResults.Add(result);
        await db.SaveChangesAsync();

        await using var read = NewScope();
        var stored = await Db(read).MatchingResults.AsNoTracking().SingleAsync(r => r.Id == result.Id);

        Assert.Equal(MatchingMode.Complementary, stored.Mode);
        Assert.Equal(0.82, stored.Score, 3);
        Assert.Equal(2, stored.Reasons.Count);
        Assert.Equal(MatchReasonCodes.SharedInterests, stored.Reasons[0].Code);
        Assert.Equal(["Gaming", "Zeichnen"], stored.Reasons[0].Items);
    }

    [Fact]
    public async Task Changing_reasons_is_detected_and_saved()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        var groupId = await AddGroupAsync(db);
        var result = new MatchingResult { UserId = userId, GroupId = groupId, CreatedAt = DateTime.UtcNow, Reasons = [new MatchReason(MatchReasonCodes.SharedGoals, ["A"])] };
        db.MatchingResults.Add(result);
        await db.SaveChangesAsync();

        result.Reasons.Add(new MatchReason(MatchReasonCodes.SimilarActivityTimes, ["Abends"]));
        await db.SaveChangesAsync();

        await using var read = NewScope();
        var stored = await Db(read).MatchingResults.AsNoTracking().SingleAsync(r => r.Id == result.Id);
        Assert.Equal(2, stored.Reasons.Count);
    }

    [Fact]
    public async Task Deleting_a_group_removes_its_members_and_interests()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var groupId = await AddGroupAsync(db);
        db.GroupInterests.Add(new GroupInterest { GroupId = groupId, InterestId = 1 });
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = await AddUserAsync(db), JoinedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await db.Groups.Where(g => g.Id == groupId).ExecuteDeleteAsync();

        Assert.Equal(0, await db.GroupMembers.CountAsync(m => m.GroupId == groupId));
        Assert.Equal(0, await db.GroupInterests.CountAsync(i => i.GroupId == groupId));
    }

    [Fact]
    public async Task Deleting_a_user_removes_their_matching_data_but_keeps_the_catalog()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        var groupId = await AddGroupAsync(db);
        db.UserInterests.Add(new UserInterest { UserId = userId, InterestId = 2, CreatedAt = DateTime.UtcNow });
        db.UserGoals.Add(new UserGoal { UserId = userId, GoalId = 1, CreatedAt = DateTime.UtcNow });
        db.MatchingPreferences.Add(new MatchingPreference { UserId = userId, UpdatedAt = DateTime.UtcNow });
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId, JoinedAt = DateTime.UtcNow });
        db.GroupJoinHistory.Add(new GroupJoinHistory { UserId = userId, GroupId = groupId, Event = GroupJoinEvent.Joined, OccurredAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync();

        Assert.Equal(0, await db.UserInterests.CountAsync(x => x.UserId == userId));
        Assert.Equal(0, await db.UserGoals.CountAsync(x => x.UserId == userId));
        Assert.Equal(0, await db.MatchingPreferences.CountAsync(x => x.UserId == userId));
        Assert.Equal(0, await db.GroupMembers.CountAsync(x => x.UserId == userId));
        Assert.Equal(0, await db.GroupJoinHistory.CountAsync(x => x.UserId == userId));
        Assert.True(await db.Interests.AnyAsync(i => i.Id == 2));
    }

    [Fact]
    public async Task A_catalog_interest_cannot_be_deleted_while_users_reference_it()
    {
        await using var scope = NewScope();
        var db = Db(scope);
        var userId = await AddUserAsync(db);
        db.UserInterests.Add(new UserInterest { UserId = userId, InterestId = 3, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        // ExecuteDelete umgeht den Change Tracker, daher meldet PostgreSQL den Fremdschlüssel-Fehler direkt.
        var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(
            () => db.Interests.Where(i => i.Id == 3).ExecuteDeleteAsync());
        // Die Beziehung ist auf Restrict gestellt, PostgreSQL meldet das mit eigenem Code (23001) statt 23503.
        Assert.Equal(Npgsql.PostgresErrorCodes.RestrictViolation, error.SqlState);
    }
}
