using Messenger.Application.Matching;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Matching;

/// <summary>
/// Der Matching-Lauf gegen eine echte PostgreSQL-Datenbank. Jeder Test bekommt eine frische Datenbank,
/// weil der Pool wartender Nutzer sonst von anderen Tests beeinflusst würde.
/// </summary>
public sealed class MatchingRunTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private int _counter;
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private AsyncServiceScope Scope() => _factory.Services.CreateAsyncScope();

    /// <summary>Legt einen Nutzer mit abgeschlossenem Onboarding an. Wer später angelegt wird, wartet kürzer.</summary>
    private async Task<Guid> AddUserAsync(
        int[] interests,
        int[]? goals = null,
        bool allowAssignments = true,
        GroupSizePreference size = GroupSizePreference.Medium)
    {
        await using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var number = ++_counter;
        var user = new ApplicationUser { UserName = $"user{number}", Email = $"user{number}@example.test" };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        db.UserInterests.AddRange(interests.Select(id => new UserInterest { UserId = user.Id, InterestId = id, CreatedAt = Start }));
        db.UserGoals.AddRange((goals ?? []).Select(id => new UserGoal { UserId = user.Id, GoalId = id, CreatedAt = Start }));
        db.MatchingPreferences.Add(new MatchingPreference
        {
            UserId = user.Id,
            GroupSize = size,
            AllowAssignments = allowAssignments,
            OnboardingCompletedAt = Start.AddMinutes(number),
            UpdatedAt = Start,
        });
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Guid[]> AddUsersAsync(int count, int[] interests, int[]? goals = null,
        GroupSizePreference size = GroupSizePreference.Medium)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            ids.Add(await AddUserAsync(interests, goals, size: size));
        }

        return ids.ToArray();
    }

    private async Task<MatchingRunResult> RunAsync()
    {
        await using var scope = Scope();
        return await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
    }

    private async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = Scope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static readonly int[] Creative = [Zeichnen, Musik, Fotografie];
    private static readonly int[] Gamer = [Gaming, Filme, Buecher];

    // --- Gruppenbildung ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Four_matching_users_form_a_new_group()
    {
        var users = await AddUsersAsync(4, Creative, [GoalProjects]);

        var result = await RunAsync();

        Assert.Equal(new MatchingRunResult(0, 1, 4, 0), result);
        var members = await QueryAsync(db => db.GroupMembers.Where(m => m.Status == GroupMemberStatus.Active).ToListAsync());
        Assert.Equal(4, members.Count);
        Assert.Equal(users.Order(), members.Select(m => m.UserId).Order());
    }

    [Fact]
    public async Task The_person_who_waited_longest_becomes_admin()
    {
        var users = await AddUsersAsync(4, Creative);

        await RunAsync();

        var members = await QueryAsync(db => db.GroupMembers.ToListAsync());
        Assert.Equal(GroupRole.Admin, members.Single(m => m.UserId == users[0]).Role);
        Assert.All(members.Where(m => m.UserId != users[0]), m => Assert.Equal(GroupRole.Member, m.Role));
    }

    [Fact]
    public async Task The_new_group_is_named_after_its_strongest_shared_interests_and_gets_a_topic()
    {
        await AddUsersAsync(4, Creative, [GoalProjects]);

        await RunAsync();

        var group = await QueryAsync(db => db.Groups.Include(g => g.Interests).SingleAsync());
        Assert.Equal("Zeichnen & Musik", group.Name);
        Assert.Equal(GroupTopic.Creativity, group.Topic);
        Assert.Equal(MatchingMode.Combined, group.Mode);
        Assert.Equal(8, group.TargetSize);
        Assert.Equal(GroupStatus.Active, group.Status);
        Assert.Equal([Zeichnen, Musik, Fotografie], group.Interests.Select(i => i.InterestId).Order());
    }

    [Fact]
    public async Task Gamers_get_the_gaming_topic()
    {
        await AddUsersAsync(4, Gamer);

        await RunAsync();

        Assert.Equal(GroupTopic.Gaming, (await QueryAsync(db => db.Groups.SingleAsync())).Topic);
    }

    [Fact]
    public async Task Every_assignment_is_documented_with_result_reasons_and_history()
    {
        await AddUsersAsync(4, Creative, [GoalProjects]);

        await RunAsync();

        var results = await QueryAsync(db => db.MatchingResults.ToListAsync());
        Assert.Equal(4, results.Count);
        Assert.All(results, r =>
        {
            Assert.InRange(r.Score, 0.9, 1.0);
            Assert.Contains(r.Reasons, reason => reason.Code == MatchReasonCodes.SharedInterests);
            Assert.Contains(r.Reasons, reason => reason.Code == MatchReasonCodes.SharedGoals);
        });
        Assert.Equal(4, await QueryAsync(db => db.GroupAssignments.CountAsync()));
        Assert.Equal(4, await QueryAsync(db => db.GroupJoinHistory.CountAsync(h => h.Event == GroupJoinEvent.Joined)));

        // Jede Zuordnung verweist auf das Ergebnis, das sie begründet.
        var assignments = await QueryAsync(db => db.GroupAssignments.ToListAsync());
        Assert.All(assignments, a => Assert.Contains(results, r => r.Id == a.MatchingResultId && r.UserId == a.UserId));
    }

    [Fact]
    public async Task Three_matching_users_keep_waiting()
    {
        await AddUsersAsync(3, Creative);

        var result = await RunAsync();

        Assert.Equal(new MatchingRunResult(0, 0, 0, 3), result);
        Assert.Equal(0, await QueryAsync(db => db.Groups.CountAsync()));
    }

    [Fact]
    public async Task The_group_forms_as_soon_as_the_fourth_person_arrives()
    {
        await AddUsersAsync(3, Creative);
        await RunAsync();

        await AddUserAsync(Creative);
        var result = await RunAsync();

        Assert.Equal(1, result.GroupsCreated);
        Assert.Equal(4, await QueryAsync(db => db.GroupMembers.CountAsync()));
    }

    [Fact]
    public async Task Different_interest_clusters_form_separate_groups()
    {
        await AddUsersAsync(4, Creative);
        await AddUsersAsync(4, Gamer);

        var result = await RunAsync();

        Assert.Equal(2, result.GroupsCreated);
        var groups = await QueryAsync(db => db.Groups.ToListAsync());
        Assert.Contains(groups, g => g.Topic == GroupTopic.Creativity);
        Assert.Contains(groups, g => g.Topic == GroupTopic.Gaming);
    }

    // --- Bestehende Gruppen ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_matching_user_joins_the_existing_group_instead_of_founding_another()
    {
        await AddUsersAsync(4, Creative);
        await RunAsync();
        var newcomer = await AddUserAsync(Creative);

        var result = await RunAsync();

        Assert.Equal(new MatchingRunResult(1, 0, 0, 0), result);
        Assert.Equal(1, await QueryAsync(db => db.Groups.CountAsync()));
        var members = await QueryAsync(db => db.GroupMembers.Where(m => m.Status == GroupMemberStatus.Active).ToListAsync());
        Assert.Equal(5, members.Count);
        Assert.Contains(members, m => m.UserId == newcomer && m.Role == GroupRole.Member);
    }

    [Fact]
    public async Task A_user_whose_interests_do_not_fit_stays_in_the_pool()
    {
        await AddUsersAsync(4, Creative);
        await RunAsync();
        await AddUserAsync(Gamer);

        var result = await RunAsync();

        Assert.Equal(new MatchingRunResult(0, 0, 0, 1), result);
    }

    [Fact]
    public async Task Users_who_already_have_a_group_are_not_placed_again()
    {
        await AddUsersAsync(4, Creative);
        await RunAsync();

        // Weitere Läufe, auch mit neuen Wartenden, verschieben niemanden.
        await AddUsersAsync(2, Gamer);
        await RunAsync();
        await RunAsync();

        var activePerUser = await QueryAsync(async db =>
            (await db.GroupMembers.Where(m => m.Status == GroupMemberStatus.Active).ToListAsync())
            .GroupBy(m => m.UserId).Select(g => g.Count()).ToList());
        Assert.All(activePerUser, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task A_full_group_does_not_take_more_members()
    {
        // Kleine Gruppen: Richtwert 4, höchstens 6 Mitglieder.
        await AddUsersAsync(4, Creative, size: GroupSizePreference.Small);
        await RunAsync();
        await AddUsersAsync(3, Creative, size: GroupSizePreference.Small);

        var result = await RunAsync();

        Assert.Equal(2, result.AssignedToExistingGroups);
        Assert.Equal(1, result.UsersStillWaiting);
        Assert.Equal(6, await QueryAsync(db => db.GroupMembers.CountAsync(m => m.Status == GroupMemberStatus.Active)));
    }

    [Fact]
    public async Task Archived_groups_do_not_receive_new_members()
    {
        await AddUsersAsync(4, Creative);
        await RunAsync();
        await QueryAsync(async db => await db.Groups.ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, GroupStatus.Archived)));
        await AddUserAsync(Creative);

        var result = await RunAsync();

        Assert.Equal(0, result.AssignedToExistingGroups);
        Assert.Equal(1, result.UsersStillWaiting);
    }

    [Fact]
    public async Task Quiet_groups_still_receive_new_members_because_quiet_is_only_a_label()
    {
        await AddUsersAsync(4, Creative);
        await RunAsync();
        await QueryAsync(async db => await db.Groups.ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, GroupStatus.Inactive)));
        await AddUserAsync(Creative);

        var result = await RunAsync();

        Assert.Equal(1, result.AssignedToExistingGroups);
    }

    // --- Ausschlüsse -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Users_who_paused_assignments_are_ignored()
    {
        var paused = await AddUserAsync(Creative, allowAssignments: false);
        await AddUsersAsync(3, Creative);

        var result = await RunAsync();

        Assert.Equal(new MatchingRunResult(0, 0, 0, 3), result);
        Assert.DoesNotContain(await QueryAsync(db => db.GroupMembers.ToListAsync()), m => m.UserId == paused);
    }

    [Fact]
    public async Task Users_without_finished_onboarding_are_ignored()
    {
        await AddUsersAsync(3, Creative);
        await QueryAsync(async db =>
        {
            var user = new ApplicationUser { UserName = "nochoffen", Email = "offen@example.test" };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.UserInterests.AddRange(Creative.Select(id => new UserInterest { UserId = user.Id, InterestId = id, CreatedAt = Start }));
            db.MatchingPreferences.Add(new MatchingPreference { UserId = user.Id, UpdatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

        var result = await RunAsync();

        Assert.Equal(0, result.GroupsCreated);
    }

    [Fact]
    public async Task A_group_the_user_left_is_never_assigned_again_but_other_groups_are_possible()
    {
        var users = await AddUsersAsync(4, Creative);
        await RunAsync();
        var groupId = (await QueryAsync(db => db.Groups.SingleAsync())).Id;
        var leaver = users[3];

        await QueryAsync(async db =>
        {
            var member = await db.GroupMembers.SingleAsync(m => m.UserId == leaver);
            member.Status = GroupMemberStatus.Left;
            member.LeftAt = Start.AddHours(1);
            db.GroupJoinHistory.Add(new GroupJoinHistory { UserId = leaver, GroupId = groupId, Event = GroupJoinEvent.Left, OccurredAt = Start.AddHours(1) });
            await db.SaveChangesAsync();
            return 0;
        });

        // Allein bleibt der Nutzer im Pool und kehrt nicht in die alte Gruppe zurück.
        var alone = await RunAsync();
        Assert.Equal(new MatchingRunResult(0, 0, 0, 1), alone);
        Assert.DoesNotContain(
            await QueryAsync(db => db.GroupMembers.Where(m => m.Status == GroupMemberStatus.Active).ToListAsync()),
            m => m.UserId == leaver);

        // Steht die alte Gruppe nicht mehr zur Verfügung (hier: archiviert), entsteht mit drei neuen Gleichgesinnten
        // eine andere Gruppe, in der der Nutzer wieder willkommen ist.
        await QueryAsync(async db => await db.Groups.ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, GroupStatus.Archived)));
        await AddUsersAsync(3, Creative);
        var withOthers = await RunAsync();

        Assert.Equal(1, withOthers.GroupsCreated);
        var newMembership = await QueryAsync(db => db.GroupMembers.SingleAsync(m => m.UserId == leaver && m.Status == GroupMemberStatus.Active));
        Assert.NotEqual(groupId, newMembership.GroupId);
    }

    // --- Verlässlichkeit ---------------------------------------------------------------------------------------

    [Fact]
    public async Task A_second_run_without_news_changes_nothing()
    {
        await AddUsersAsync(4, Creative);
        await RunAsync();
        var before = await QueryAsync(async db => (
            await db.Groups.CountAsync(), await db.GroupMembers.CountAsync(), await db.MatchingResults.CountAsync()));

        var again = await RunAsync();

        Assert.Equal(new MatchingRunResult(0, 0, 0, 0), again);
        var after = await QueryAsync(async db => (
            await db.Groups.CountAsync(), await db.GroupMembers.CountAsync(), await db.MatchingResults.CountAsync()));
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task Parallel_runs_never_create_duplicate_groups_or_memberships()
    {
        await AddUsersAsync(4, Creative);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(RunAsync)));

        Assert.Equal(1, results.Sum(r => r.GroupsCreated));
        Assert.Equal(1, await QueryAsync(db => db.Groups.CountAsync()));
        Assert.Equal(4, await QueryAsync(db => db.GroupMembers.CountAsync()));
    }

    [Fact]
    public async Task An_empty_database_is_fine()
    {
        Assert.Equal(new MatchingRunResult(0, 0, 0, 0), await RunAsync());
    }

    [Fact]
    public async Task A_run_records_when_it_finished()
    {
        var state = _factory.Services.GetRequiredService<IMatchingRunState>();
        Assert.Null(state.LastRunAt);

        await RunAsync();

        Assert.NotNull(state.LastRunAt);
        Assert.InRange(state.LastRunAt!.Value, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task The_minimum_group_size_comes_from_the_configuration()
    {
        _factory.ApplyEnvironment();
        using var small = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.PostConfigure<MatchingOptions>(o => o.MinGroupSize = 3)));
        await AddUsersAsync(3, Creative);

        await using var scope = small.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);

        Assert.Equal(1, result.GroupsCreated);
    }

    [Fact]
    public void Configuration_values_are_bound_to_the_engine_options()
    {
        var options = _factory.Services.GetRequiredService<IOptions<MatchingOptions>>().Value;

        Assert.Equal(4, options.MinGroupSize);
        Assert.Equal(0.35, options.MinAssignmentScore);
        Assert.Equal(0.30, options.MinGroupCohesion);
        Assert.Equal(5, options.Weights.Count);
    }
}
