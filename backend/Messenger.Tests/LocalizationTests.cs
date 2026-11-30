using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Messenger.Api.Infrastructure;
using Messenger.Application.Auth.Dtos;
using Messenger.Application.Profiles.Dtos;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Messenger.Tests;

/// <summary>
/// Sprachumschaltung (ADR-009): Der Client schickt seine Sprache als <c>Accept-Language</c>, der Server antwortet mit
/// Fehlertexten in dieser Sprache. Deutsch bleibt die Vorgabe.
/// </summary>
public sealed class LocalizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private HttpClient NewClient(string? language)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        if (language is not null)
        {
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        }

        return client;
    }

    private static async Task<string> TitleOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("title").GetString()!;
    }

    private static async Task<string[]> FieldErrors(HttpResponseMessage response, string field)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = json.RootElement.TryGetProperty("errors", out var e) ? e : default;
        return errors.ValueKind == JsonValueKind.Object && errors.TryGetProperty(field, out var list)
            ? list.EnumerateArray().Select(x => x.GetString()!).ToArray()
            : [];
    }

    // --- Spracherkennung ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, "de")]
    [InlineData("", "de")]
    [InlineData("de", "de")]
    [InlineData("de-DE,de;q=0.9,en;q=0.8", "de")]
    [InlineData("en", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("EN-us,en;q=0.9", "en")]
    [InlineData("fr-FR,fr;q=0.9", "de")]
    [InlineData("fr, en;q=0.5", "en")]
    public void The_language_comes_from_the_first_known_language_of_the_header(string? header, string expected) =>
        Assert.Equal(expected, ServerTexts.LanguageOf(header));

    // --- Antworten ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Errors_are_german_by_default()
    {
        var response = await NewClient(null).PostAsync("/api/auth/login", TestClient.LoginPayload("nobody@example.test", "Falsch1234"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("E-Mail oder Passwort ist falsch.", await TitleOf(response));
    }

    [Fact]
    public async Task Errors_are_english_when_the_client_asks_for_english()
    {
        var response = await NewClient("en").PostAsync("/api/auth/login", TestClient.LoginPayload("nobody@example.test", "Falsch1234"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Email or password is incorrect.", await TitleOf(response));
    }

    [Fact]
    public async Task Validation_errors_are_translated_in_the_title_and_for_each_field()
    {
        var client = NewClient("en-GB");

        var response = await client.PostAsync("/api/auth/register",
            TestClient.RegisterPayload(TestClient.UniqueEmail(), password: "kurzkurzkurz"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Please check your input.", await TitleOf(response));
        var messages = await FieldErrors(response, "password");
        Assert.Contains("The password needs at least one uppercase letter.", messages);
    }

    [Fact]
    public async Task Service_errors_with_field_details_are_translated()
    {
        var client = NewClient("en");
        var auth = await (await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail())))
            .ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);

        var response = await client.PutAsJsonAsync("/api/matching/me/interests", new { interestIds = new[] { 1 } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Please check your input.", await TitleOf(response));
    }

    [Fact]
    public async Task Texts_with_numbers_keep_their_numbers()
    {
        var client = NewClient("en");
        var auth = await (await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail())))
            .ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);

        var response = await client.GetAsync("/api/search?q=a");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var messages = await FieldErrors(response, "q");
        Assert.Contains(messages.Concat(await FieldErrors(response, "q")), m => m.StartsWith("Please enter at least 2 letters or digits."));
    }

    [Fact]
    public async Task The_profile_language_can_be_set_to_english()
    {
        var client = NewClient("en");
        var auth = await (await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail())))
            .ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);

        var response = await client.PutAsJsonAsync("/api/profile/me",
            new UpdateProfileRequest("Mia", null, "en", "Europe/Berlin", true, false, false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await client.GetFromJsonAsync<ProfileBody>("/api/profile/me", TestClient.Json);
        Assert.Equal("en", profile!.Language);
    }

    private sealed record ProfileBody(string Language);

    // --- Texte -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Bitte wähle mindestens 3 Interessen.", "Please choose at least 3 interests.")]
    [InlineData("Du kannst höchstens 3 Chats anheften. Löse zuerst einen anderen.", "You can pin at most 3 chats. Unpin another one first.")]
    [InlineData("Du kannst eine Nachricht nur 15 Minuten lang bearbeiten.", "You can only edit a message for 15 minutes.")]
    [InlineData("Die Datei ist zu groß. Erlaubt sind bis zu 10 MB.", "The file is too large. Files up to 10 MB are allowed.")]
    [InlineData("Gerät nicht gefunden.", "Device not found.")]
    public void Texts_with_and_without_numbers_are_translated(string german, string english) =>
        Assert.Equal(english, ServerTexts.Translate(german, "en"));

    [Fact]
    public void Unknown_texts_and_german_stay_as_they_are()
    {
        Assert.Equal("Etwas Neues, das noch niemand übersetzt hat.", ServerTexts.Translate("Etwas Neues, das noch niemand übersetzt hat.", "en"));
        Assert.Equal("Gerät nicht gefunden.", ServerTexts.Translate("Gerät nicht gefunden.", "de"));
        Assert.Equal("", ServerTexts.Translate("", "en"));
    }

    /// <summary>
    /// Findet im Quelltext jede deutsche Meldung, die an Clients geht, und verlangt eine englische Fassung. So fällt eine
    /// neue Meldung ohne Übersetzung sofort im Test auf und nicht erst bei einem englischen Nutzer.
    /// </summary>
    [Fact]
    public void Every_message_in_the_source_has_an_english_text()
    {
        var root = FindBackendRoot();
        var sites = new Regex(
            @"(WithMessage\(|new Error\(ErrorCode\.\w+,\s*|new\(ErrorCode\.\w+,\s*|Fail\(ErrorCode\.\w+,\s*|Invalid\(|Title = |\[""\w+""\] = \[)\s*\$?""((?:[^""\\]|\\.)*)""",
            RegexOptions.Singleline);
        var missing = new SortedSet<string>();
        var scanned = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.Contains("Migrations/")
                || relative.StartsWith("Messenger.Tests/") || relative.Contains("Seeding/"))
            {
                continue;
            }

            foreach (Match match in sites.Matches(File.ReadAllText(file)))
            {
                var text = match.Groups[2].Value;
                if (!Regex.IsMatch(text, @"[äöüß]|\b(Bitte|Du|Die|Der|Das|Diese|Dieser|Dieses|Keine|Nicht|Zu|Mindestens|Ungültig\w*)\b"))
                {
                    continue;
                }

                scanned++;
                // Interpolierte Texte: Platzhalter {…} durch eine Zahl ersetzen, wie sie zur Laufzeit erscheint.
                var runtime = Regex.Replace(text, @"\{[^}]+\}", "7");
                if (!ServerTexts.HasTranslation(runtime))
                {
                    missing.Add(text);
                }
            }
        }

        Assert.True(scanned > 50, $"Es wurden nur {scanned} Meldungen gefunden. Stimmt der Suchpfad?");
        Assert.Empty(missing);
    }

    private static string FindBackendRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Messenger.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Messenger.slnx nicht gefunden.");
    }
}
