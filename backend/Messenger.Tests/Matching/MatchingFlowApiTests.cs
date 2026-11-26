using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Groups.Dtos;
using Messenger.Application.Matching;
using Messenger.Application.Matching.Dtos;
using Messenger.Domain.Matching;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Matching;

/// <summary>Der Weg eines Nutzers über die HTTP-API: Onboarding, Warten, Zuordnung, „Meine Gruppen“.</summary>
public sealed class MatchingFlowApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<HttpClient> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        client.Authorize((await response.ReadAsync<AuthBody>()).AccessToken);
        return client;
    }

    private static async Task FinishOnboardingAsync(HttpClient client, int[] interests, int[]? goals = null)
    {
        await client.PutAsJsonAsync("/api/matching/me/interests", new { interestIds = interests }, TestClient.Json);
        if (goals is not null)
        {
            await client.PutAsJsonAsync("/api/matching/me/goals", new { goalIds = goals }, TestClient.Json);
        }

        var complete = await client.PostAsync("/api/matching/me/onboarding/complete");
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
    }

    private async Task<MatchingRunResult> RunJobAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None);
    }

    private static Task<MatchingStatusDto> StatusAsync(HttpClient client) =>
        client.GetAsync("/api/matching/me/status").ContinueWith(t => t.Result.ReadAsync<MatchingStatusDto>()).Unwrap();

    private static Task<List<GroupSummaryDto>> MyGroupsAsync(HttpClient client) =>
        client.GetAsync("/api/groups/mine").ContinueWith(t => t.Result.ReadAsync<List<GroupSummaryDto>>()).Unwrap();

    private static readonly int[] Creative = [1, 2, 4];

    [Fact]
    public async Task Status_and_groups_require_authentication()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/matching/me/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/groups/mine")).StatusCode);
    }

    [Fact]
    public async Task A_new_user_needs_onboarding_and_has_no_groups()
    {
        var client = await SignedInAsync();

        var status = await StatusAsync(client);

        Assert.Equal(MatchingState.NeedsOnboarding, status.State);
        Assert.Null(status.WaitingSince);
        Assert.Equal(0, status.GroupCount);
        Assert.Empty(await MyGroupsAsync(client));
    }

    [Fact]
    public async Task After_onboarding_the_user_is_waiting_until_enough_people_match()
    {
        var client = await SignedInAsync();
        await FinishOnboardingAsync(client, Creative);

        var status = await StatusAsync(client);

        Assert.Equal(MatchingState.Waiting, status.State);
        Assert.NotNull(status.WaitingSince);
        Assert.Null(status.LastCheckedAt);
    }

    [Fact]
    public async Task The_status_shows_when_the_job_last_checked()
    {
        var client = await SignedInAsync();
        await FinishOnboardingAsync(client, Creative);

        await RunJobAsync();

        var status = await StatusAsync(client);
        Assert.Equal(MatchingState.Waiting, status.State);
        Assert.NotNull(status.LastCheckedAt);
    }

    [Fact]
    public async Task Four_matching_users_end_up_in_a_group_they_can_see_with_reasons()
    {
        var clients = new List<HttpClient>();
        for (var i = 0; i < 4; i++)
        {
            var client = await SignedInAsync();
            await FinishOnboardingAsync(client, Creative, [5]);
            clients.Add(client);
        }

        var result = await RunJobAsync();

        Assert.Equal(1, result.GroupsCreated);
        foreach (var client in clients)
        {
            var status = await StatusAsync(client);
            Assert.Equal(MatchingState.InGroup, status.State);
            Assert.Equal(1, status.GroupCount);

            var group = Assert.Single(await MyGroupsAsync(client));
            Assert.Equal("Zeichnen & Musik", group.Name);
            Assert.Equal("Creativity", group.Topic);
            Assert.Equal("Active", group.Status);
            Assert.Equal(4, group.MemberCount);
            Assert.Contains("Zeichnen", group.Interests);

            var shared = Assert.Single(group.Reasons, r => r.Code == MatchReasonCodes.SharedInterests);
            Assert.Equal(["Zeichnen", "Musik", "Fotografie"], shared.Items);
            Assert.Contains(group.Reasons, r => r.Code == MatchReasonCodes.SharedGoals && r.Items.Contains("Gemeinsame Projekte"));
        }
    }

    [Fact]
    public async Task Exactly_one_member_is_admin_and_the_others_are_members()
    {
        var clients = new List<HttpClient>();
        for (var i = 0; i < 4; i++)
        {
            var client = await SignedInAsync();
            await FinishOnboardingAsync(client, Creative);
            clients.Add(client);
        }
        await RunJobAsync();

        var roles = new List<string>();
        foreach (var client in clients)
        {
            roles.Add((await MyGroupsAsync(client)).Single().Role);
        }

        Assert.Equal(1, roles.Count(r => r == "Admin"));
        Assert.Equal(3, roles.Count(r => r == "Member"));
    }

    [Fact]
    public async Task Users_outside_a_group_see_only_their_own_groups()
    {
        for (var i = 0; i < 4; i++)
        {
            await FinishOnboardingAsync(await SignedInAsync(), Creative);
        }
        var outsider = await SignedInAsync();
        await FinishOnboardingAsync(outsider, [10, 11, 12]);
        await RunJobAsync();

        Assert.Empty(await MyGroupsAsync(outsider));
        Assert.Equal(MatchingState.Waiting, (await StatusAsync(outsider)).State);
    }

    [Fact]
    public async Task A_paused_user_stays_waiting_even_with_matching_people()
    {
        var paused = await SignedInAsync();
        await FinishOnboardingAsync(paused, Creative);
        await paused.PutAsJsonAsync("/api/matching/me/preferences", new
        {
            mode = "Combined", groupSize = "Medium", openness = "Medium", intensity = "Normal",
            activityTimes = Array.Empty<string>(), allowAssignments = false,
        }, TestClient.Json);
        for (var i = 0; i < 3; i++)
        {
            await FinishOnboardingAsync(await SignedInAsync(), Creative);
        }

        await RunJobAsync();

        Assert.Equal(MatchingState.Waiting, (await StatusAsync(paused)).State);
        Assert.Empty(await MyGroupsAsync(paused));
    }
}
