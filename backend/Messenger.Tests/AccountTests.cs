using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Messenger.Api.Controllers;
using Messenger.Application.Auth.Dtos;
using Messenger.Infrastructure.Auth;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Messenger.Tests;

/// <summary>
/// Konten ohne Mailserver (ADR-010): E-Mail-Bestätigung und Passwort zurücksetzen über das lokale Postfach. Diese Tests
/// laufen mit Bestätigungspflicht, alle anderen Tests ohne.
/// </summary>
public sealed class AccountTests : IClassFixture<AccountTests.ConfirmingFactory>
{
    public sealed class ConfirmingFactory() : ApiFactory(new AccountSettings(RequireConfirmation: true));

    private const string NewPassword = "Neues-Passwort-2026";
    private readonly ConfirmingFactory _factory;

    public AccountTests(ConfirmingFactory factory)
    {
        _factory = factory;
        // Eine andere Factory kann die Prozess-Umgebung überschrieben haben.
        factory.ApplyEnvironment();
    }

    private HttpClient NewClient(string? language = null)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        if (language is not null)
        {
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        }

        return client;
    }

    private sealed record Link(Guid UserId, string Token);

    private static readonly Regex LinkPattern = new(@"[?&]userId=(?<id>[0-9a-fA-F-]{36})&token=(?<token>[A-Za-z0-9_-]+)", RegexOptions.Compiled);

    private static async Task<List<LocalMailDto>> MailsAsync(HttpClient client, string to)
    {
        var mails = await client.GetFromJsonAsync<List<LocalMailDto>>($"/api/dev/mailbox?to={Uri.EscapeDataString(to)}", TestClient.Json);
        return mails!;
    }

    private static async Task<(LocalMailDto Mail, Link Link)> LastMailAsync(HttpClient client, string to, string kind)
    {
        var mail = (await MailsAsync(client, to)).First(m => m.Kind == kind);
        var match = LinkPattern.Match(mail.Body);
        Assert.True(match.Success, "Die Mail enthält keinen Link.");
        return (mail, new Link(Guid.Parse(match.Groups["id"].Value), match.Groups["token"].Value));
    }

    private static Task<HttpResponseMessage> Register(HttpClient client, string email, string password = TestClient.Password) =>
        client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email, password: password));

    private static Task<HttpResponseMessage> Login(HttpClient client, string email, string password = TestClient.Password) =>
        client.PostAsync("/api/auth/login", TestClient.LoginPayload(email, password));

    private static Task<HttpResponseMessage> Confirm(HttpClient client, Link link) =>
        client.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequest(link.UserId, link.Token));

    private static Task<HttpResponseMessage> Reset(HttpClient client, Link link, string password = NewPassword) =>
        client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(link.UserId, link.Token, password));

    private async Task<string> ConfirmedAccountAsync(HttpClient client)
    {
        var email = TestClient.UniqueEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(client, email)).StatusCode);
        var (_, link) = await LastMailAsync(client, email, "ConfirmEmail");
        Assert.Equal(HttpStatusCode.NoContent, (await Confirm(client, link)).StatusCode);
        return email;
    }

    // --- Registrierung und Bestätigung -------------------------------------------------------------------------

    [Fact]
    public async Task Registering_gives_no_session_but_a_mail_with_a_link()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();

        var response = await Register(client, email);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Null(response.SetCookieHeader());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"confirmationRequired\":true", body);
        Assert.DoesNotContain("accessToken", body);

        var mails = await MailsAsync(client, email);
        var mail = Assert.Single(mails);
        Assert.Equal("ConfirmEmail", mail.Kind);
        Assert.Contains("/confirm-email?userId=", mail.Body);
    }

    [Fact]
    public async Task Logging_in_before_confirming_is_refused_but_only_with_the_right_password()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);

        var right = await Login(client, email);
        var wrong = await Login(client, email, "Falsch-Passwort-1");

        Assert.Equal(HttpStatusCode.Forbidden, right.StatusCode);
        using (var json = JsonDocument.Parse(await right.Content.ReadAsStringAsync()))
        {
            Assert.Equal("EmailNotConfirmed", json.RootElement.GetProperty("code").GetString());
        }

        // Wer das Passwort nicht kennt, erfährt nicht, ob die Adresse unbestätigt ist.
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    [Fact]
    public async Task The_link_confirms_the_address_and_login_then_works()
    {
        var client = NewClient();
        var email = await ConfirmedAccountAsync(client);

        var login = await Login(client, email);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.False(string.IsNullOrEmpty((await login.ReadAsync<AuthBody>()).AccessToken));
    }

    [Fact]
    public async Task A_confirmation_link_works_only_once()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);
        var (_, link) = await LastMailAsync(client, email, "ConfirmEmail");

        Assert.Equal(HttpStatusCode.NoContent, (await Confirm(client, link)).StatusCode);
        var again = await Confirm(client, link);

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Theory]
    [InlineData("kein-token")]
    [InlineData("AAAA")]
    [InlineData("%%%")]
    public async Task Broken_links_are_refused_the_same_way(string token)
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);
        var (_, link) = await LastMailAsync(client, email, "ConfirmEmail");

        var wrongToken = await Confirm(client, link with { Token = token });
        var unknownUser = await Confirm(client, link with { UserId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.BadRequest, wrongToken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownUser.StatusCode);
        Assert.Equal(await wrongToken.Content.ReadAsStringAsync(), await unknownUser.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_link_of_one_user_does_not_confirm_another()
    {
        var client = NewClient();
        var a = TestClient.UniqueEmail();
        var b = TestClient.UniqueEmail();
        await Register(client, a);
        await Register(client, b);
        var (_, linkA) = await LastMailAsync(client, a, "ConfirmEmail");
        var (_, linkB) = await LastMailAsync(client, b, "ConfirmEmail");

        var mixed = await Confirm(client, new Link(linkB.UserId, linkA.Token));

        Assert.Equal(HttpStatusCode.BadRequest, mixed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Login(client, b)).StatusCode);
    }

    [Fact]
    public async Task Resending_sends_a_new_mail_only_for_unconfirmed_accounts_and_always_answers_the_same()
    {
        var client = NewClient();
        var pending = TestClient.UniqueEmail();
        await Register(client, pending);
        var confirmed = await ConfirmedAccountAsync(client);
        var unknown = TestClient.UniqueEmail();

        var codes = new List<HttpStatusCode>();
        foreach (var email in new[] { pending, confirmed, unknown })
        {
            codes.Add((await client.PostAsJsonAsync("/api/auth/resend-confirmation", new ResendConfirmationRequest(email))).StatusCode);
        }

        Assert.All(codes, c => Assert.Equal(HttpStatusCode.NoContent, c));
        Assert.Equal(2, (await MailsAsync(client, pending)).Count);
        Assert.Single(await MailsAsync(client, confirmed));
        Assert.Empty(await MailsAsync(client, unknown));
    }

    [Fact]
    public async Task The_newest_link_confirms_even_if_an_older_mail_exists()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);
        await client.PostAsJsonAsync("/api/auth/resend-confirmation", new ResendConfirmationRequest(email));

        var (_, newest) = await LastMailAsync(client, email, "ConfirmEmail");

        Assert.Equal(HttpStatusCode.NoContent, (await Confirm(client, newest)).StatusCode);
    }

    // --- Passwort zurücksetzen ---------------------------------------------------------------------------------

    [Fact]
    public async Task Forgot_password_answers_the_same_for_known_and_unknown_addresses_and_mails_only_known_ones()
    {
        var client = NewClient();
        var known = await ConfirmedAccountAsync(client);
        var unknown = TestClient.UniqueEmail();

        var a = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(known));
        var b = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(unknown));

        Assert.Equal(HttpStatusCode.NoContent, a.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, b.StatusCode);
        Assert.Equal(await a.Content.ReadAsStringAsync(), await b.Content.ReadAsStringAsync());
        Assert.Contains(await MailsAsync(client, known), m => m.Kind == "ResetPassword");
        Assert.Empty(await MailsAsync(client, unknown));
    }

    [Fact]
    public async Task The_reset_link_sets_a_new_password_and_the_old_one_stops_working()
    {
        var client = NewClient();
        var email = await ConfirmedAccountAsync(client);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));
        var (_, link) = await LastMailAsync(client, email, "ResetPassword");

        var reset = await Reset(client, link);

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(client, email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(client, email)).StatusCode);
    }

    [Fact]
    public async Task A_reset_link_works_only_once()
    {
        var client = NewClient();
        var email = await ConfirmedAccountAsync(client);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));
        var (_, link) = await LastMailAsync(client, email, "ResetPassword");

        Assert.Equal(HttpStatusCode.NoContent, (await Reset(client, link)).StatusCode);
        var again = await Reset(client, link, "Noch-ein-Passwort-77");

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(client, email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_weak_new_password_is_refused_and_the_link_stays_usable()
    {
        var client = NewClient();
        var email = await ConfirmedAccountAsync(client);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));
        var (_, link) = await LastMailAsync(client, email, "ResetPassword");

        var weak = await Reset(client, link, "kurz");
        var good = await Reset(client, link);

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, good.StatusCode);
    }

    [Fact]
    public async Task Resetting_ends_all_sessions()
    {
        var client = NewClient();
        var email = await ConfirmedAccountAsync(client);
        var session = await (await client.PostAsync("/api/auth/login", TestClient.LoginPayload(email, platform: "Android", deviceId: "phone-1")))
            .ReadAsync<AuthBody>();
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));
        var (_, link) = await LastMailAsync(client, email, "ResetPassword");

        await Reset(client, link);

        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Resetting_lifts_a_lockout_after_failed_attempts()
    {
        var client = NewClient();
        var email = await ConfirmedAccountAsync(client);
        for (var i = 0; i < 5; i++)
        {
            await Login(client, email, "Falsch-Passwort-1");
        }

        Assert.Equal((HttpStatusCode)423, (await Login(client, email)).StatusCode);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));
        var (_, link) = await LastMailAsync(client, email, "ResetPassword");
        await Reset(client, link);

        Assert.Equal(HttpStatusCode.OK, (await Login(client, email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_reset_by_mail_also_confirms_the_address()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));
        var (_, link) = await LastMailAsync(client, email, "ResetPassword");

        await Reset(client, link);

        Assert.Equal(HttpStatusCode.OK, (await Login(client, email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_confirmation_link_cannot_be_used_to_reset_a_password()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);
        var (_, link) = await LastMailAsync(client, email, "ConfirmEmail");

        var reset = await Reset(client, link);

        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
    }

    // --- Sprache und Postfach ------------------------------------------------------------------------------------

    [Fact]
    public async Task Mails_follow_the_language_of_the_request()
    {
        var client = NewClient("en");
        var english = TestClient.UniqueEmail();
        var german = TestClient.UniqueEmail();

        await Register(client, english);
        await Register(NewClient(), german);

        Assert.Equal("Confirm your email address for WeeOo", Assert.Single(await MailsAsync(client, english)).Subject);
        Assert.Equal("Bestätige deine E-Mail-Adresse für WeeOo", Assert.Single(await MailsAsync(client, german)).Subject);
    }

    [Fact]
    public async Task Account_errors_are_translated()
    {
        var client = NewClient("en");
        var email = TestClient.UniqueEmail();
        await Register(client, email);

        var login = await Login(client, email);
        var link = await Confirm(client, new Link(Guid.NewGuid(), "x"));

        Assert.Contains("Please confirm your email address first", await login.Content.ReadAsStringAsync());
        Assert.Contains("The link is invalid or has expired", await link.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Links_live_shorter_for_resets_than_for_confirmations()
    {
        var services = _factory.Services;
        var confirm = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Identity.DataProtectionTokenProviderOptions>>().Value;
        var reset = services.GetRequiredService<IOptions<ResetPasswordTokenProviderOptions>>().Value;

        Assert.Equal(TimeSpan.FromHours(24), confirm.TokenLifespan);
        Assert.Equal(TimeSpan.FromMinutes(60), reset.TokenLifespan);
    }

    [Fact]
    public async Task The_mailbox_can_be_cleared()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await Register(client, email);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/dev/mailbox")).StatusCode);

        Assert.Empty(await MailsAsync(client, email));
    }
}

/// <summary>Das lokale Postfach ist aus, wenn es nicht ausdrücklich eingeschaltet ist (so ist es in jeder echten Umgebung).</summary>
public sealed class MailboxSwitchTests
{
    [Fact]
    public async Task Without_the_switch_the_mailbox_does_not_exist()
    {
        using var factory = new ConfiguredApiFactory(new ApiFactory.AccountSettings(Mailbox: false));
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/dev/mailbox")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/dev/mailbox")).StatusCode);
    }
}
