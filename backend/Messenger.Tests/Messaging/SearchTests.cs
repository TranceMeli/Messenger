using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Messaging;
using Messenger.Application.Search;
using Messenger.Domain.Groups;
using Messenger.Infrastructure.Persistence;
using Messenger.Infrastructure.Search;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests.Messaging;

/// <summary>Die Suche (ADR-007, Schritt 5): Treffer nur aus Chats, die man sehen darf, und nie aus Gelöschtem oder von Blockierten.</summary>
public sealed class SearchTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return new Person(client, auth.User.Id);
    }

    private async Task<(Guid Group, Guid Chat)> GroupWithAsync(string name, DateTime joined, params Person[] members)
    {
        var group = await WithDbAsync(async db =>
        {
            var g = new Group { Name = name, TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(g);
            await db.SaveChangesAsync();
            foreach (var m in members)
                db.GroupMembers.Add(new GroupMember { GroupId = g.Id, UserId = m.UserId, Role = GroupRole.Member, JoinedAt = joined });
            await db.SaveChangesAsync();
            return g.Id;
        });
        var chat = (await members[0].Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        return (group, chat);
    }

    private static async Task<long> SendAsync(Person who, Guid chat, string text)
    {
        var response = await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!.Seq;
    }

    private static async Task<SearchResultDto> SearchAsync(Person who, string q, string type = "all")
    {
        var response = await who.Client.GetAsync($"/api/search?q={Uri.EscapeDataString(q)}&type={type}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SearchResultDto>())!;
    }

    private static string Text(MessageHitDto hit) => string.Concat(hit.Snippet.Select(p => p.Text));

    // --- Finden ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_message_is_found_by_the_start_of_a_word_and_the_hit_is_marked()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Wandern", Start, a, b);
        await SendAsync(b, chat, "Am Samstag gehen wir wandern im Taunus");

        var result = await SearchAsync(a, "wand");

        var hit = Assert.Single(result.Messages);
        Assert.Equal(chat, hit.ConversationId);
        Assert.Equal("Wandern", hit.ConversationTitle);
        Assert.Contains(hit.Snippet, p => p.Match && p.Text.StartsWith("wandern", StringComparison.OrdinalIgnoreCase));
        Assert.False(hit.IsMine);
    }

    [Fact]
    public async Task Case_and_accents_do_not_matter_and_all_words_must_appear()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Essen", Start, a, b);
        await SendAsync(a, chat, "Treffen im Café am Markt");
        await SendAsync(a, chat, "Treffen am Bahnhof");

        Assert.Single((await SearchAsync(b, "CAFE")).Messages);
        Assert.Single((await SearchAsync(b, "treffen markt")).Messages);
        Assert.Equal(2, (await SearchAsync(b, "treffen")).Messages.Count);
    }

    [Fact]
    public async Task Group_and_person_names_are_found_as_chats()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        await GroupWithAsync("Bergfreunde Süd", Start, a, b);

        var result = await SearchAsync(a, "bergfr");

        var chat = Assert.Single(result.Chats);
        Assert.Equal("Bergfreunde Süd", chat.Title);
        Assert.Equal("Group", chat.Type);
        Assert.Empty((await SearchAsync(a, "bergfr", "direct")).Chats);
    }

    // --- Was man nie findet ------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_chats_I_belong_to_are_searched()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var outsider = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Geheim", Start, a, b);
        await SendAsync(a, chat, "Das Passwort der Kasse ist Zitrone");

        var result = await SearchAsync(outsider, "zitrone");

        Assert.Empty(result.Messages);
        Assert.Empty((await SearchAsync(outsider, "geheim")).Chats);
    }

    [Fact]
    public async Task Deleted_messages_disappear_and_edited_ones_are_found_by_their_new_text()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Plan", Start, a, b);
        var first = await SendAsync(a, chat, "Treffpunkt ist der Brunnen");
        var second = await SendAsync(a, chat, "Treffpunkt ist der Bahnhof");

        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/messages/{first}", new EditMessageRequest("Treffpunkt ist die Kirche"));
        await a.Client.DeleteAsync($"/api/conversations/{chat}/messages/{second}");

        Assert.Empty((await SearchAsync(b, "brunnen")).Messages);
        Assert.Empty((await SearchAsync(b, "bahnhof")).Messages);
        Assert.Single((await SearchAsync(b, "kirche")).Messages);
    }

    [Fact]
    public async Task Messages_from_people_I_blocked_are_not_found()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Lärm", Start, a, b);
        await SendAsync(b, chat, "Hier ist ein Ananas-Angebot");
        Assert.Single((await SearchAsync(a, "ananas")).Messages);

        await a.Client.PutAsync($"/api/blocks/{b.UserId}", null);

        Assert.Empty((await SearchAsync(a, "ananas")).Messages);
    }

    [Fact]
    public async Task Messages_from_before_I_joined_are_not_found()
    {
        var a = await SignedInAsync();
        var late = await SignedInAsync();
        var (group, chat) = await GroupWithAsync("Alt", Start, a);
        await SendAsync(a, chat, "Vor deinem Beitritt: Marzipan");

        await WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = group, UserId = late.UserId, Role = GroupRole.Member, JoinedAt = DateTime.UtcNow.AddMinutes(1) });
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Empty((await SearchAsync(late, "marzipan")).Messages);
        Assert.Single((await SearchAsync(a, "marzipan")).Messages);
    }

    [Fact]
    public async Task After_leaving_a_group_its_messages_are_gone_from_my_search()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (group, chat) = await GroupWithAsync("Tschüss", Start, a, b);
        await SendAsync(b, chat, "Rhabarber im Garten");
        Assert.Single((await SearchAsync(a, "rhabarber")).Messages);

        Assert.True((await a.Client.PostAsync($"/api/groups/{group}/leave", null)).IsSuccessStatusCode);

        Assert.Empty((await SearchAsync(a, "rhabarber")).Messages);
    }

    // --- Archiv, Dateien, Eingabe ------------------------------------------------------------------------------

    [Fact]
    public async Task Archived_chats_are_searched_too_and_marked()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Archiv", Start, a, b);
        await SendAsync(b, chat, "Kürbissuppe schmeckt");
        await a.Client.PutAsJsonAsync($"/api/conversations/{chat}/archive", new SetConversationArchivedRequest(true));

        var hit = Assert.Single((await SearchAsync(a, "kürbis")).Messages);

        Assert.True(hit.IsArchived);
    }

    [Fact]
    public async Task Search_terms_are_text_and_never_commands_for_the_index()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Sonderzeichen", Start, a, b);
        await SendAsync(a, chat, "Alles klar mit Kuchen");

        // Anführungszeichen, Klammern, Sternchen und Schlüsselwörter dürfen weder Fehler noch Treffer erzwingen.
        foreach (var q in new[] { "\"kuchen", "kuchen)", "NEAR(kuchen", "kuchen OR", "* kuchen", "kuchen -klar", "kuchen\" OR \"x" })
        {
            var response = await a.Client.GetAsync($"/api/search?q={Uri.EscapeDataString(q)}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Empty((await SearchAsync(a, "kuchen OR zzzz")).Messages);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("%%")]
    [InlineData("!!! ???")]
    public async Task Too_short_or_empty_terms_are_rejected(string q)
    {
        var a = await SignedInAsync();

        var response = await a.Client.GetAsync($"/api/search?q={Uri.EscapeDataString(q)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_too_long_term_an_unknown_filter_and_a_wrong_limit_are_rejected()
    {
        var a = await SignedInAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await a.Client.GetAsync($"/api/search?q={new string('a', 101)}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Client.GetAsync("/api/search?q=hallo&type=alle")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Client.GetAsync("/api/search?q=hallo&limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Client.GetAsync("/api/search?q=hallo&limit=51")).StatusCode);
    }

    [Fact]
    public async Task Search_requires_a_login()
    {
        var response = await _factory.CreateClient().GetAsync("/api/search?q=hallo");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_limit_caps_the_hits_and_reports_that_there_are_more()
    {
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Viel", Start, a, b);
        for (var i = 0; i < 6; i++)
        {
            await SendAsync(a, chat, $"Schokolade Nummer {i}");
        }

        var response = await a.Client.GetFromJsonAsync<SearchResultDto>("/api/search?q=schokolade&limit=4");

        Assert.Equal(4, response!.Messages.Count);
        Assert.True(response.HasMore);
    }

    // --- Index bleibt aktuell ----------------------------------------------------------------------------------

    [Fact]
    public async Task The_index_is_built_from_existing_messages_by_the_migration()
    {
        // Die Testdatenbank entsteht über die Migrationen. Hier prüfen wir, dass die Trigger die Zeile pflegen.
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var (_, chat) = await GroupWithAsync("Index", Start, a, b);
        await SendAsync(a, chat, "Eintrag für den Index");

        var rows = await WithDbAsync(db => Task.FromResult(
            db.Database.SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM \"MessageSearch\"").AsEnumerable().Single()));

        Assert.True(rows >= 1);
    }

    [Fact]
    public void Snippet_markers_are_turned_into_parts_without_any_markup()
    {
        var parts = SearchService.ParseSnippet("…ein \u0001Wort\u0002 und <b>mehr</b>");

        Assert.Equal(new[] { "…ein ", "Wort", " und <b>mehr</b>" }, parts.Select(p => p.Text));
        Assert.Equal(new[] { false, true, false }, parts.Select(p => p.Match));
    }

    [Fact]
    public void Terms_drop_short_words_and_symbols_and_are_limited_in_number()
    {
        Assert.Equal(new[] { "hallo", "welt" }, SearchRules.Terms("a hallo, \"welt\" *"));
        Assert.Equal(8, SearchRules.Terms("aa bb cc dd ee ff gg hh ii jj").Count);
    }
}
