using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Catalog.Dtos;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests;

public class CatalogApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> SignedInClientAsync()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        client.Authorize((await response.ReadAsync<AuthBody>()).AccessToken);
        return client;
    }

    [Fact]
    public async Task Catalog_requires_authentication()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/catalog/interests")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/catalog/goals")).StatusCode);
    }

    [Fact]
    public async Task Interests_are_grouped_by_category_in_display_order()
    {
        var client = await SignedInClientAsync();

        var categories = await (await client.GetAsync("/api/catalog/interests"))
            .ReadAsync<List<InterestCategoryDto>>();

        Assert.Equal(["kreativ", "technik-wissen", "freizeit"], categories.Select(c => c.Key));
        Assert.Equal(15, categories.Sum(c => c.Interests.Count));
        Assert.All(categories, c => Assert.NotEmpty(c.Interests));

        // Innerhalb einer Kategorie alphabetisch, damit Nutzer Interessen schnell finden.
        var creativeNames = categories[0].Interests.Select(i => i.Name).ToList();
        Assert.Equal(creativeNames.Order(StringComparer.Ordinal), creativeNames);
    }

    [Fact]
    public async Task Interests_contain_the_topics_from_the_product_concept()
    {
        var client = await SignedInClientAsync();

        var names = (await (await client.GetAsync("/api/catalog/interests")).ReadAsync<List<InterestCategoryDto>>())
            .SelectMany(c => c.Interests)
            .Select(i => i.Name)
            .ToHashSet();

        Assert.Superset(
            new HashSet<string>
            {
                "Gaming", "Musik", "Musikproduktion", "Zeichnen", "Fotografie", "Programmierung", "Technologie",
                "Filme und Serien", "Bücher", "Sport", "Kochen", "Reisen", "Wissenschaft", "Gesellschaft",
                "Kreative Projekte",
            },
            names);
    }

    [Fact]
    public async Task Pending_and_rejected_interests_are_not_offered()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Interests.Add(new Interest { CategoryId = 1, Key = "ausstehend-test", Name = "Ausstehend", Status = InterestStatus.Pending, CreatedAt = DateTime.UtcNow });
            db.Interests.Add(new Interest { CategoryId = 1, Key = "abgelehnt-test", Name = "Abgelehnt", Status = InterestStatus.Rejected, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var client = await SignedInClientAsync();

        var names = (await (await client.GetAsync("/api/catalog/interests")).ReadAsync<List<InterestCategoryDto>>())
            .SelectMany(c => c.Interests)
            .Select(i => i.Name)
            .ToList();

        Assert.DoesNotContain("Ausstehend", names);
        Assert.DoesNotContain("Abgelehnt", names);
        Assert.Equal(15, names.Count);
    }

    [Fact]
    public async Task Goals_list_the_eight_conversation_goals_in_order()
    {
        var client = await SignedInClientAsync();

        var goals = await (await client.GetAsync("/api/catalog/goals")).ReadAsync<List<GoalDto>>();

        Assert.Equal(8, goals.Count);
        Assert.Equal("new-people", goals[0].Key);
        Assert.Equal("creative-collaboration", goals[^1].Key);
        Assert.All(goals, g => Assert.False(string.IsNullOrWhiteSpace(g.Description)));
    }
}
