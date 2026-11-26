using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Auth;
using Messenger.Infrastructure.Auth;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Tests;

public class AuthApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private HttpClient NewClient(bool cookies = true) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = cookies, AllowAutoRedirect = false });

    [Fact]
    public async Task Register_web_sets_httponly_refresh_cookie_and_keeps_token_out_of_body()
    {
        var client = NewClient();

        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = response.SetCookieHeader();
        Assert.NotNull(cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);

        var body = await response.ReadAsync<AuthBody>();
        Assert.False(string.IsNullOrEmpty(body.AccessToken));
        Assert.Null(body.RefreshToken);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Register_with_existing_email_returns_conflict()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email));

        var second = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Register_with_weak_password_returns_validation_errors()
    {
        var client = NewClient();

        var response = await client.PostAsync("/api/auth/register",
            TestClient.RegisterPayload(TestClient.UniqueEmail(), password: "kurz"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("password", text);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_generic_unauthorized()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email));

        var wrongPassword = await client.PostAsync("/api/auth/login", TestClient.LoginPayload(email, "Falsches-Passwort1"));
        var unknownUser = await client.PostAsync("/api/auth/login", TestClient.LoginPayload(TestClient.UniqueEmail()));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), await unknownUser.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_locks_account_after_repeated_failures()
    {
        var client = NewClient();
        var email = TestClient.UniqueEmail();
        await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email));

        for (var i = 0; i < 5; i++)
        {
            await client.PostAsync("/api/auth/login", TestClient.LoginPayload(email, "Falsches-Passwort1"));
        }

        var locked = await client.PostAsync("/api/auth/login", TestClient.LoginPayload(email));
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_cookie_and_returns_working_access_token()
    {
        var client = NewClient();
        var register = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var firstCookie = TestClient.CookieValue(register.SetCookieHeader()!);

        var refresh = await client.PostWithCsrfAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var secondCookie = TestClient.CookieValue(refresh.SetCookieHeader()!);
        Assert.NotEqual(firstCookie, secondCookie);

        var body = await refresh.ReadAsync<AuthBody>();
        var api = factory.CreateClient();
        api.Authorize(body.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/profile/me")).StatusCode);
    }

    [Fact]
    public async Task Refresh_without_csrf_header_is_forbidden()
    {
        var client = NewClient();
        await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));

        var response = await client.PostAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_from_foreign_origin_is_forbidden()
    {
        var client = NewClient();
        await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
        {
            Content = JsonContent.Create(new { }),
        };
        request.Headers.Add(ApiFactory.Csrf, "1");
        request.Headers.Add("Origin", "https://evil.example");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_any_token_is_unauthorized()
    {
        var response = await NewClient().PostWithCsrfAsync("/api/auth/refresh");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Reused_refresh_token_revokes_the_whole_device()
    {
        // Parallelitäts-Toleranz abschalten, damit die Wiederverwendung sofort als Diebstahl gilt.
        factory.ApplyEnvironment();
        using var strict = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.PostConfigure<JwtOptions>(o => o.RefreshReuseGraceSeconds = 0)));
        var client = strict.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var register = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var oldCookie = TestClient.CookieValue(register.SetCookieHeader()!);

        var rotated = await SendRefreshAsync(client, oldCookie);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var newCookie = TestClient.CookieValue(rotated.SetCookieHeader()!);

        await Task.Delay(50);
        var replay = await SendRefreshAsync(client, oldCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        // Auch der legitime neue Token ist jetzt widerrufen.
        var afterTheft = await SendRefreshAsync(client, newCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, afterTheft.StatusCode);
    }

    [Fact]
    public async Task Parallel_reuse_within_grace_window_does_not_revoke_the_device()
    {
        var client = NewClient(cookies: false);
        var register = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var oldCookie = TestClient.CookieValue(register.SetCookieHeader()!);

        var rotated = await SendRefreshAsync(client, oldCookie);
        var newCookie = TestClient.CookieValue(rotated.SetCookieHeader()!);

        var replay = await SendRefreshAsync(client, oldCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        var stillValid = await SendRefreshAsync(client, newCookie);
        Assert.Equal(HttpStatusCode.OK, stillValid.StatusCode);
    }

    [Fact]
    public async Task Native_client_receives_refresh_token_in_body_and_never_a_cookie()
    {
        var client = NewClient(cookies: false);

        var register = await client.PostAsync("/api/auth/register",
            TestClient.RegisterPayload(TestClient.UniqueEmail(), platform: "Android"));
        var body = await register.ReadAsync<AuthBody>();

        Assert.Null(register.SetCookieHeader());
        Assert.False(string.IsNullOrEmpty(body.RefreshToken));

        var refresh = await client.PostAsync("/api/auth/refresh", new { refreshToken = body.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var rotated = await refresh.ReadAsync<AuthBody>();
        Assert.NotEqual(body.RefreshToken, rotated.RefreshToken);
    }

    [Fact]
    public async Task Web_device_cannot_refresh_via_request_body()
    {
        var client = NewClient(cookies: false);
        var register = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var cookieToken = TestClient.CookieValue(register.SetCookieHeader()!);

        var response = await client.PostAsync("/api/auth/refresh", new { refreshToken = cookieToken });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Native_device_cannot_refresh_via_cookie()
    {
        var client = NewClient(cookies: false);
        var register = await client.PostAsync("/api/auth/register",
            TestClient.RegisterPayload(TestClient.UniqueEmail(), platform: "Desktop"));
        var token = (await register.ReadAsync<AuthBody>()).RefreshToken!;

        var response = await SendRefreshAsync(client, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_session_and_clears_the_cookie()
    {
        var client = NewClient(cookies: false);
        var register = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var cookie = TestClient.CookieValue(register.SetCookieHeader()!);

        var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout") { Content = JsonContent.Create(new { }) };
        logout.Headers.Add(ApiFactory.Csrf, "1");
        logout.Headers.Add("Cookie", $"weeoo_rt={cookie}");
        var logoutResponse = await client.SendAsync(logout);

        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);
        Assert.Contains("expires=", logoutResponse.SetCookieHeader() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        var refresh = await SendRefreshAsync(client, cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Protected_endpoints_require_a_valid_access_token()
    {
        var client = NewClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/profile/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/devices")).StatusCode);

        client.Authorize("das.ist.kein-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/profile/me")).StatusCode);
    }

    [Fact]
    public async Task Access_token_contains_user_and_device_claims_but_no_secrets()
    {
        var client = NewClient();
        var register = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var body = await register.ReadAsync<AuthBody>();

        var jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(body.AccessToken);

        Assert.Equal(body.User.Id.ToString(), jwt.Subject);
        Assert.Equal(body.DeviceId.ToString(), jwt.Claims.First(c => c.Type == AuthClaims.DeviceId).Value);
        Assert.DoesNotContain(jwt.Claims, c => c.Type.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.True(jwt.ValidTo - jwt.ValidFrom <= TimeSpan.FromMinutes(16));
    }

    [Fact]
    public async Task Rate_limit_blocks_excessive_auth_requests()
    {
        var statuses = new List<HttpStatusCode>();
        using (var limited = new LimitedApiFactory())
        {
            var client = limited.CreateClient();
            for (var i = 0; i < 5; i++)
            {
                var r = await client.PostAsync("/api/auth/login", TestClient.LoginPayload(TestClient.UniqueEmail()));
                statuses.Add(r.StatusCode);
            }
        }

        factory.ApplyEnvironment();

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.Equal(HttpStatusCode.Unauthorized, statuses[0]);
    }

    [Fact]
    public async Task Health_and_version_are_public()
    {
        var client = NewClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/version")).StatusCode);
    }

    [Fact]
    public void Api_services_resolve_from_the_container()
    {
        using var scope = factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAuthService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDeviceService>());
    }

    private static Task<HttpResponseMessage> SendRefreshAsync(HttpClient client, string tokenViaCookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh") { Content = JsonContent.Create(new { }) };
        request.Headers.Add(ApiFactory.Csrf, "1");
        request.Headers.Add("Origin", "http://localhost:5173");
        request.Headers.Add("Cookie", $"weeoo_rt={tokenViaCookie}");
        return client.SendAsync(request);
    }
}
