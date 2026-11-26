using Messenger.Application.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Messenger.Tests;

public sealed class DevelopmentSeederTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Seed:Accounts:0:Email"] = "plain@weeoo.test",
        ["Seed:Accounts:0:Password"] = "Sup3rGeheim-Passwort",
        ["Seed:Accounts:0:DisplayName"] = "Plain",
        ["Seed:Accounts:1:Email"] = "a@weeoo.test",
        ["Seed:Accounts:1:Password"] = "Sup3rGeheim-Passwort",
        ["Seed:Accounts:1:DisplayName"] = "A",
        ["Seed:Accounts:1:Interests:0"] = "zeichnen",
        ["Seed:Accounts:1:Interests:1"] = "musik",
        ["Seed:Accounts:1:Interests:2"] = "fotografie",
        ["Seed:Accounts:1:Goals:0"] = "shared-projects",
    }).Build();

    private async Task SeedAsync(IConfiguration config)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var seeder = new DevelopmentSeeder(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>(),
            config,
            TimeProvider.System,
            NullLogger<DevelopmentSeeder>.Instance);
        await seeder.SeedAsync();
    }

    [Fact]
    public async Task Accounts_with_interests_are_set_up_and_waiting_in_the_pool()
    {
        await SeedAsync(Config());

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Email == "a@weeoo.test");
        var preference = await db.MatchingPreferences.SingleAsync(p => p.UserId == user.Id);

        Assert.NotNull(preference.OnboardingCompletedAt);
        Assert.Equal(3, await db.UserInterests.CountAsync(i => i.UserId == user.Id));
        Assert.Equal(1, await db.UserGoals.CountAsync(g => g.UserId == user.Id));
    }

    [Fact]
    public async Task Accounts_without_interests_still_have_to_complete_onboarding()
    {
        await SeedAsync(Config());

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Email == "plain@weeoo.test");

        Assert.False(await db.MatchingPreferences.AnyAsync(p => p.UserId == user.Id));
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing()
    {
        await SeedAsync(Config());
        await SeedAsync(Config());

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(3, await db.UserInterests.CountAsync());
    }

    [Fact]
    public async Task Seeded_waiting_accounts_form_a_group_once_enough_people_have_joined()
    {
        var dict = new Dictionary<string, string?>();
        for (var i = 0; i < 4; i++)
        {
            dict[$"Seed:Accounts:{i}:Email"] = $"p{i}@weeoo.test";
            dict[$"Seed:Accounts:{i}:Password"] = "Sup3rGeheim-Passwort";
            dict[$"Seed:Accounts:{i}:DisplayName"] = $"P{i}";
            dict[$"Seed:Accounts:{i}:Interests:0"] = "zeichnen";
            dict[$"Seed:Accounts:{i}:Interests:1"] = "musik";
            dict[$"Seed:Accounts:{i}:Interests:2"] = "fotografie";
        }
        await SeedAsync(new ConfigurationBuilder().AddInMemoryCollection(dict).Build());

        await using var scope = _factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);

        Assert.Equal(1, result.GroupsCreated);
    }
}
