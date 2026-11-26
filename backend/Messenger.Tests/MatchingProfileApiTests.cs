using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Matching.Dtos;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests;

public class MatchingProfileApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> SignedInClientAsync()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        client.Authorize((await response.ReadAsync<AuthBody>()).AccessToken);
        return client;
    }

    private static Task<HttpResponseMessage> PutInterests(HttpClient client, params int[] ids) =>
        client.PutAsJsonAsync("/api/matching/me/interests", new { interestIds = ids }, TestClient.Json);

    private static Task<HttpResponseMessage> PutGoals(HttpClient client, params int[] ids) =>
        client.PutAsJsonAsync("/api/matching/me/goals", new { goalIds = ids }, TestClient.Json);

    private static async Task<MatchingProfileDto> GetProfile(HttpClient client) =>
        await (await client.GetAsync("/api/matching/me")).ReadAsync<MatchingProfileDto>();

    [Fact]
    public async Task All_endpoints_require_authentication()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/matching/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PutInterests(client, 1, 2, 3)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PutGoals(client, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/matching/me/onboarding/complete")).StatusCode);
    }

    [Fact]
    public async Task A_new_user_has_empty_selections_and_default_preferences()
    {
        var client = await SignedInClientAsync();

        var profile = await GetProfile(client);

        Assert.Empty(profile.InterestIds);
        Assert.Empty(profile.GoalIds);
        Assert.False(profile.OnboardingCompleted);
        Assert.Equal(MatchingMode.Combined, profile.Preferences.Mode);
        Assert.Equal(GroupSizePreference.Medium, profile.Preferences.GroupSize);
        Assert.Equal(ConversationIntensity.Normal, profile.Preferences.Intensity);
        Assert.Empty(profile.Preferences.ActivityTimes);
        Assert.True(profile.Preferences.AllowAssignments);
    }

    [Fact]
    public async Task Reading_the_profile_does_not_create_database_rows()
    {
        var client = await SignedInClientAsync();
        await GetProfile(client);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
            .ReadJwtToken(client.DefaultRequestHeaders.Authorization!.Parameter).Subject);

        Assert.False(await db.MatchingPreferences.AnyAsync(p => p.UserId == userId));
    }

    [Fact]
    public async Task Interests_are_saved_and_returned_sorted()
    {
        var client = await SignedInClientAsync();

        var response = await PutInterests(client, 10, 1, 6);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([1, 6, 10], (await response.ReadAsync<MatchingProfileDto>()).InterestIds);
        Assert.Equal([1, 6, 10], (await GetProfile(client)).InterestIds);
    }

    [Fact]
    public async Task Saving_interests_replaces_the_previous_selection()
    {
        var client = await SignedInClientAsync();
        await PutInterests(client, 1, 2, 3);

        await PutInterests(client, 3, 4, 5);

        Assert.Equal([3, 4, 5], (await GetProfile(client)).InterestIds);
    }

    [Fact]
    public async Task Duplicate_interest_ids_are_counted_once()
    {
        var client = await SignedInClientAsync();

        var tooFew = await PutInterests(client, 1, 1, 2);
        var ok = await PutInterests(client, 1, 1, 2, 3);

        Assert.Equal(HttpStatusCode.BadRequest, tooFew.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal([1, 2, 3], (await GetProfile(client)).InterestIds);
    }

    [Theory]
    [InlineData(new int[] { })]
    [InlineData(new[] { 1, 2 })]
    public async Task Fewer_than_three_interests_are_rejected(int[] ids)
    {
        var client = await SignedInClientAsync();

        var response = await PutInterests(client, ids);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("mindestens 3", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Too_many_interests_are_rejected()
    {
        var client = await SignedInClientAsync();

        var response = await PutInterests(client, Enumerable.Range(1, 31).ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_interest_ids_are_rejected_and_nothing_is_saved()
    {
        var client = await SignedInClientAsync();
        await PutInterests(client, 1, 2, 3);

        var response = await PutInterests(client, 4, 5, 9999);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("interestIds", await response.Content.ReadAsStringAsync());
        Assert.Equal([1, 2, 3], (await GetProfile(client)).InterestIds);
    }

    [Fact]
    public async Task Pending_interests_cannot_be_selected()
    {
        int pendingId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = new Interest { CategoryId = 1, Key = $"pending-{Guid.NewGuid():N}", Name = "Vorschlag", Status = InterestStatus.Pending, CreatedAt = DateTime.UtcNow };
            db.Interests.Add(pending);
            await db.SaveChangesAsync();
            pendingId = pending.Id;
        }
        var client = await SignedInClientAsync();

        var response = await PutInterests(client, 1, 2, pendingId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Goals_are_optional_and_can_be_cleared()
    {
        var client = await SignedInClientAsync();

        var saved = await PutGoals(client, 5, 4);
        Assert.Equal([4, 5], (await saved.ReadAsync<MatchingProfileDto>()).GoalIds);

        var cleared = await PutGoals(client);
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Empty((await GetProfile(client)).GoalIds);
    }

    [Fact]
    public async Task Unknown_goals_are_rejected()
    {
        var client = await SignedInClientAsync();

        var response = await PutGoals(client, 1, 9999);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Preferences_round_trip_including_activity_times()
    {
        var client = await SignedInClientAsync();

        var response = await client.PutAsJsonAsync("/api/matching/me/preferences", new
        {
            mode = "Complementary",
            groupSize = "Small",
            openness = "High",
            intensity = "Lively",
            activityTimes = new[] { "Evening", "Weekend" },
            allowAssignments = false,
        }, TestClient.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preferences = (await GetProfile(client)).Preferences;
        Assert.Equal(MatchingMode.Complementary, preferences.Mode);
        Assert.Equal(GroupSizePreference.Small, preferences.GroupSize);
        Assert.Equal(OpennessLevel.High, preferences.Openness);
        Assert.Equal(ConversationIntensity.Lively, preferences.Intensity);
        Assert.Equal([ActivityTimes.Evening, ActivityTimes.Weekend], preferences.ActivityTimes);
        Assert.False(preferences.AllowAssignments);
    }

    [Theory]
    [InlineData("None")]
    [InlineData("Sometimes")]
    public async Task Invalid_activity_times_are_rejected(string time)
    {
        var client = await SignedInClientAsync();

        var response = await client.PutAsJsonAsync("/api/matching/me/preferences", new
        {
            mode = "Combined",
            groupSize = "Medium",
            openness = "Medium",
            intensity = "Normal",
            activityTimes = new[] { time },
            allowAssignments = true,
        }, TestClient.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Onboarding_cannot_be_completed_without_three_interests()
    {
        var client = await SignedInClientAsync();

        var response = await client.PostAsync("/api/matching/me/onboarding/complete");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await GetProfile(client)).OnboardingCompleted);
    }

    [Fact]
    public async Task Completing_onboarding_marks_the_user_and_is_idempotent()
    {
        var client = await SignedInClientAsync();
        await PutInterests(client, 1, 2, 3);

        var first = await client.PostAsync("/api/matching/me/onboarding/complete");
        var firstStamp = await StoredCompletionTimeAsync(client);
        await Task.Delay(30);
        var second = await client.PostAsync("/api/matching/me/onboarding/complete");

        Assert.True((await first.ReadAsync<MatchingProfileDto>()).OnboardingCompleted);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(firstStamp, await StoredCompletionTimeAsync(client));
    }

    [Fact]
    public async Task Changing_interests_after_onboarding_keeps_the_user_in_the_pool()
    {
        var client = await SignedInClientAsync();
        await PutInterests(client, 1, 2, 3);
        await client.PostAsync("/api/matching/me/onboarding/complete");

        await PutInterests(client, 4, 5, 6);

        var profile = await GetProfile(client);
        Assert.True(profile.OnboardingCompleted);
        Assert.Equal([4, 5, 6], profile.InterestIds);
    }

    [Fact]
    public async Task Users_only_see_their_own_selection()
    {
        var first = await SignedInClientAsync();
        var second = await SignedInClientAsync();
        await PutInterests(first, 1, 2, 3);

        Assert.Empty((await GetProfile(second)).InterestIds);
        Assert.Equal([1, 2, 3], (await GetProfile(first)).InterestIds);
    }

    private async Task<DateTime?> StoredCompletionTimeAsync(HttpClient client)
    {
        var userId = Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
            .ReadJwtToken(client.DefaultRequestHeaders.Authorization!.Parameter).Subject);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.MatchingPreferences.Where(p => p.UserId == userId).Select(p => p.OnboardingCompletedAt).SingleAsync();
    }
}
