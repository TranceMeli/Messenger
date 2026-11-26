using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Catalog.Dtos;
using Messenger.Application.Matching.Dtos;
using Messenger.Domain.Matching;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests;

/// <summary>Interessen vorschlagen (ADR-006): privat bis zur Freigabe, Freigabe ab drei verschiedenen Personen.</summary>
public class InterestSuggestionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> SignedInClientAsync()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        client.Authorize((await response.ReadAsync<AuthBody>()).AccessToken);
        return client;
    }

    // Jeder Test bekommt eigene Namen, weil sich alle Tests dieser Klasse eine Datenbank teilen.
    private static string UniqueName(string stem) =>
        $"{stem} {new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(8).ToArray())}";

    private static Task<HttpResponseMessage> Suggest(HttpClient client, string name, int categoryId = 3) =>
        client.PostAsJsonAsync("/api/catalog/interests/suggestions", new { categoryId, name }, TestClient.Json);

    private static async Task<SuggestInterestResultDto> SuggestOk(HttpClient client, string name, int categoryId = 3)
    {
        var response = await Suggest(client, name, categoryId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<SuggestInterestResultDto>();
    }

    private static async Task<List<SuggestedInterestDto>> Mine(HttpClient client) =>
        await (await client.GetAsync("/api/catalog/interests/suggestions")).ReadAsync<List<SuggestedInterestDto>>();

    private static async Task<List<string>> CatalogNames(HttpClient client) =>
        (await (await client.GetAsync("/api/catalog/interests")).ReadAsync<List<InterestCategoryDto>>())
        .SelectMany(c => c.Interests)
        .Select(i => i.Name)
        .ToList();

    [Fact]
    public async Task Suggesting_requires_authentication()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Suggest(client, "Brettspiele")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/catalog/interests/suggestions")).StatusCode);
    }

    [Fact]
    public async Task A_new_suggestion_is_pending_and_visible_only_to_the_suggester()
    {
        var author = await SignedInClientAsync();
        var other = await SignedInClientAsync();
        var name = UniqueName("Brettspiele");

        var result = await SuggestOk(author, name);

        Assert.Equal(SuggestionOutcome.Created, result.Outcome);
        Assert.Equal(name, result.Interest.Name);
        Assert.Contains(await Mine(author), s => s.Name == name && s.CategoryId == 3);
        Assert.DoesNotContain(await Mine(other), s => s.Name == name);
        Assert.DoesNotContain(name, await CatalogNames(author));
        Assert.DoesNotContain(name, await CatalogNames(other));
    }

    [Fact]
    public async Task A_pending_suggestion_cannot_be_selected()
    {
        var author = await SignedInClientAsync();
        var created = await SuggestOk(author, UniqueName("Origami"));

        var response = await author.PutAsJsonAsync(
            "/api/matching/me/interests", new { interestIds = new[] { 1, 2, created.Interest.Id } }, TestClient.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_third_different_person_approves_the_interest_for_everyone()
    {
        var first = await SignedInClientAsync();
        var second = await SignedInClientAsync();
        var third = await SignedInClientAsync();
        var outsider = await SignedInClientAsync();
        var name = UniqueName("Bouldern");

        Assert.Equal(SuggestionOutcome.Created, (await SuggestOk(first, name)).Outcome);
        Assert.Equal(SuggestionOutcome.Supported, (await SuggestOk(second, name.ToUpperInvariant())).Outcome);
        Assert.DoesNotContain(name, await CatalogNames(outsider));

        var approved = await SuggestOk(third, name);

        Assert.Equal(SuggestionOutcome.Approved, approved.Outcome);
        Assert.Contains(name, await CatalogNames(outsider));
        // Freigegebene Vorschläge warten nicht mehr.
        Assert.DoesNotContain(await Mine(first), s => s.Name == name);

        // Wer unbeteiligt war, kann das Interesse jetzt wie jedes andere auswählen.
        var select = await outsider.PutAsJsonAsync(
            "/api/matching/me/interests", new { interestIds = new[] { 1, 2, approved.Interest.Id } }, TestClient.Json);
        Assert.Equal(HttpStatusCode.OK, select.StatusCode);
        Assert.Contains(approved.Interest.Id, (await select.ReadAsync<MatchingProfileDto>()).InterestIds);
    }

    [Fact]
    public async Task The_same_person_cannot_reach_the_threshold_alone()
    {
        var first = await SignedInClientAsync();
        var second = await SignedInClientAsync();
        var name = UniqueName("Töpfern");

        await SuggestOk(first, name);
        var again = await SuggestOk(first, name);
        await SuggestOk(second, name);
        var thirdTry = await SuggestOk(first, name);

        Assert.Equal(SuggestionOutcome.AlreadyPending, again.Outcome);
        Assert.Equal(SuggestionOutcome.AlreadyPending, thirdTry.Outcome);
        Assert.DoesNotContain(name, await CatalogNames(first));
    }

    [Theory]
    [InlineData("Zeichnen", 1)]
    [InlineData("  zeichnen  ", 1)]
    [InlineData("ZEICHNEN", 1)]
    [InlineData("Bücher", 12)]
    [InlineData("buecher", 12)]
    [InlineData("Filme  und   Serien", 11)]
    [InlineData("filme-und-serien", 11)]
    public async Task An_existing_catalog_interest_is_recognised_whatever_the_spelling(string name, int expectedId)
    {
        var client = await SignedInClientAsync();

        var result = await SuggestOk(client, name, categoryId: 1);

        Assert.Equal(SuggestionOutcome.AlreadyExists, result.Outcome);
        Assert.Equal(expectedId, result.Interest.Id);
        Assert.Empty(await Mine(client));
    }

    [Theory]
    [InlineData("", "Bitte gib einen Namen ein")]
    [InlineData("   ", "Bitte gib einen Namen ein")]
    [InlineData("A", "mindestens 2 Zeichen")]
    [InlineData("12345", "mindestens einen Buchstaben")]
    [InlineData("Sport <script>", "Erlaubt sind")]
    [InlineData("Nazi Treffen", "nicht möglich")]
    public async Task Invalid_names_are_rejected_with_a_reason(string name, string expectedMessage)
    {
        var client = await SignedInClientAsync();

        var response = await Suggest(client, name);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expectedMessage, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_name_over_the_length_limit_is_rejected()
    {
        var client = await SignedInClientAsync();

        var response = await Suggest(client, new string('a', Interest.NameMaxLength + 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_category_is_rejected()
    {
        var client = await SignedInClientAsync();

        var response = await Suggest(client, UniqueName("Segeln"), categoryId: 999);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_person_can_have_five_pending_suggestions_at_most()
    {
        var client = await SignedInClientAsync();
        for (var i = 0; i < InterestNaming.MaxPendingPerUser; i++)
            await SuggestOk(client, UniqueName("Hobby"));

        var response = await Suggest(client, UniqueName("Hobby"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("noch geprüft", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_approved_suggestion_frees_a_slot_again()
    {
        var client = await SignedInClientAsync();
        var supporters = new[] { await SignedInClientAsync(), await SignedInClientAsync() };
        var name = UniqueName("Imkern");
        await SuggestOk(client, name);
        for (var i = 0; i < InterestNaming.MaxPendingPerUser - 1; i++)
            await SuggestOk(client, UniqueName("Hobby"));
        Assert.Equal(HttpStatusCode.Conflict, (await Suggest(client, UniqueName("Hobby"))).StatusCode);

        foreach (var supporter in supporters) await SuggestOk(supporter, name);

        Assert.Equal(HttpStatusCode.OK, (await Suggest(client, UniqueName("Hobby"))).StatusCode);
    }

    [Fact]
    public async Task A_rejected_name_stays_unavailable()
    {
        var name = UniqueName("Gesperrt");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Interests.Add(new Interest
            {
                CategoryId = 3,
                Key = InterestNaming.CreateKey(name),
                Name = name,
                Status = InterestStatus.Rejected,
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        var client = await SignedInClientAsync();

        var response = await Suggest(client, name);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await Mine(client));
    }

    [Fact]
    public async Task Simultaneous_suggestions_of_the_same_new_name_create_a_single_interest()
    {
        var clients = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SignedInClientAsync()));
        var name = UniqueName("Parkour");

        var responses = await Task.WhenAll(clients.Select(c => Suggest(c, name)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var key = InterestNaming.CreateKey(name);
        var interest = await db.Interests.SingleAsync(i => i.Key == key);
        Assert.Equal(3, await db.InterestSuggestions.CountAsync(s => s.InterestId == interest.Id));
        Assert.Equal(InterestStatus.Approved, interest.Status);
    }

    [Fact]
    public async Task Suggestions_are_limited_per_user()
    {
        // Das Limit liegt in der Testumgebung bei 10 pro Stunde. Wiederholte Vorschläge zählen mit.
        var client = await SignedInClientAsync();
        var name = UniqueName("Wandern");
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) statuses.Add((await Suggest(client, name)).StatusCode);

        Assert.Equal(10, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }
}

public class InterestNamingTests
{
    [Theory]
    [InlineData("Brettspiele", "brettspiele")]
    [InlineData("  Brett   Spiele ", "brett-spiele")]
    [InlineData("Bücher", "buecher")]
    [InlineData("Größe & Maß", "groesse-mass")]
    [InlineData("C++", "c")]
    [InlineData("Rock'n'Roll", "rock-n-roll")]
    [InlineData("Sci-Fi", "sci-fi")]
    public void The_key_ignores_case_spacing_and_umlauts(string name, string expectedKey) =>
        Assert.Equal(expectedKey, InterestNaming.CreateKey(InterestNaming.Normalize(name)));

    [Fact]
    public void Different_spellings_of_one_name_share_a_key() =>
        Assert.Equal(InterestNaming.CreateKey("Filme und Serien"), InterestNaming.CreateKey("filme-und-serien"));

    [Theory]
    [InlineData("Marschmusik")]
    [InlineData("Essex Geschichte")]
    [InlineData("Grapefruit anbauen")]
    [InlineData("C++")]
    [InlineData("Rock'n'Roll")]
    public void Harmless_names_are_not_blocked(string name) =>
        Assert.Null(InterestNaming.Validate(InterestNaming.Normalize(name)));

    [Theory]
    [InlineData("x")]
    [InlineData("123")]
    [InlineData("Hallo!")]
    [InlineData("Nazi-Treffen")]
    public void Unsuitable_names_get_a_message(string name) =>
        Assert.NotNull(InterestNaming.Validate(InterestNaming.Normalize(name)));
}
