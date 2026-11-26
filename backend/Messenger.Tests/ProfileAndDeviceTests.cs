using System.Net;
using System.Net.Http.Json;
using Messenger.Application.Auth.Dtos;
using Messenger.Application.Profiles.Dtos;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Messenger.Tests;

public class ProfileAndDeviceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Client, AuthBody Auth)> SignedInAsync(string platform = "Web", string? deviceId = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register",
            TestClient.RegisterPayload(TestClient.UniqueEmail(), platform, deviceId));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return (client, auth);
    }

    [Fact]
    public async Task New_user_gets_profile_with_defaults()
    {
        var (client, auth) = await SignedInAsync();

        var profile = await (await client.GetAsync("/api/profile/me")).ReadAsync<ProfileDto>();

        Assert.Equal(auth.User.Id, profile.UserId);
        Assert.Equal("Testperson", profile.DisplayName);
        Assert.Equal("de", profile.Language);
        Assert.True(profile.ShowBio);
        Assert.False(profile.ShowLastSeen);
    }

    [Fact]
    public async Task Profile_can_be_updated()
    {
        var (client, _) = await SignedInAsync();

        var update = new
        {
            displayName = "Melanie",
            bio = "Zeichne gern.",
            language = "en-GB",
            timeZone = "Europe/London",
            showBio = false,
            showLanguageAndTimeZone = true,
            showLastSeen = true,
        };
        var response = await client.PutAsJsonAsync("/api/profile/me", update, TestClient.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await (await client.GetAsync("/api/profile/me")).ReadAsync<ProfileDto>();
        Assert.Equal("Melanie", stored.DisplayName);
        Assert.Equal("en-GB", stored.Language);
        Assert.False(stored.ShowBio);
        Assert.True(stored.ShowLastSeen);
    }

    [Theory]
    [InlineData("", "de", "Europe/Berlin")]
    [InlineData("Name", "deutsch", "Europe/Berlin")]
    [InlineData("Name", "de", "Mars/Olympus")]
    public async Task Profile_update_rejects_invalid_input(string displayName, string language, string timeZone)
    {
        var (client, _) = await SignedInAsync();

        var response = await client.PutAsJsonAsync("/api/profile/me", new
        {
            displayName,
            bio = (string?)null,
            language,
            timeZone,
            showBio = true,
            showLanguageAndTimeZone = false,
            showLastSeen = false,
        }, TestClient.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Users_only_see_their_own_profile()
    {
        var (first, _) = await SignedInAsync();
        var (second, secondAuth) = await SignedInAsync();

        var mine = await (await second.GetAsync("/api/profile/me")).ReadAsync<ProfileDto>();
        var other = await (await first.GetAsync("/api/profile/me")).ReadAsync<ProfileDto>();

        Assert.Equal(secondAuth.User.Id, mine.UserId);
        Assert.NotEqual(mine.UserId, other.UserId);
    }

    [Fact]
    public async Task Device_list_marks_current_device()
    {
        var (client, auth) = await SignedInAsync();

        var devices = await (await client.GetAsync("/api/devices")).ReadAsync<List<DeviceDto>>();

        var current = Assert.Single(devices);
        Assert.Equal(auth.DeviceId, current.Id);
        Assert.True(current.IsCurrent);
    }

    [Fact]
    public async Task Revoke_others_logs_out_other_devices_but_keeps_current()
    {
        var email = TestClient.UniqueEmail();
        var web = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var registered = await web.PostAsync("/api/auth/register", TestClient.RegisterPayload(email));
        web.Authorize((await registered.ReadAsync<AuthBody>()).AccessToken);

        var phone = factory.CreateClient();
        var login = await phone.PostAsync("/api/auth/login", TestClient.LoginPayload(email, platform: "Android", deviceId: "phone-1"));
        var phoneAuth = await login.ReadAsync<AuthBody>();
        Assert.NotNull(phoneAuth.RefreshToken);

        var revoke = await web.PostAsync("/api/devices/revoke-others");
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);

        var remaining = await (await web.GetAsync("/api/devices")).ReadAsync<List<DeviceDto>>();
        Assert.Single(remaining);

        var phoneRefresh = await phone.PostAsync("/api/auth/refresh", new { refreshToken = phoneAuth.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, phoneRefresh.StatusCode);
    }

    [Fact]
    public async Task Single_device_can_be_revoked_but_not_a_foreign_one()
    {
        var email = TestClient.UniqueEmail();
        var web = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var registered = await web.PostAsync("/api/auth/register", TestClient.RegisterPayload(email));
        web.Authorize((await registered.ReadAsync<AuthBody>()).AccessToken);

        var phone = factory.CreateClient();
        var phoneAuth = await (await phone.PostAsync("/api/auth/login",
            TestClient.LoginPayload(email, platform: "Android", deviceId: "phone-2"))).ReadAsync<AuthBody>();

        var revoked = await web.DeleteAsync($"/api/devices/{phoneAuth.DeviceId}");
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

        var (stranger, strangerAuth) = await SignedInAsync();
        var foreign = await stranger.DeleteAsync($"/api/devices/{phoneAuth.DeviceId}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.NotEqual(phoneAuth.DeviceId, strangerAuth.DeviceId);
    }

    [Fact]
    public async Task Login_on_same_device_replaces_the_previous_session()
    {
        var email = TestClient.UniqueEmail();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(email, deviceId: "same-browser"));

        var login = await client.PostAsync("/api/auth/login", TestClient.LoginPayload(email, deviceId: "same-browser"));
        client.Authorize((await login.ReadAsync<AuthBody>()).AccessToken);

        var devices = await (await client.GetAsync("/api/devices")).ReadAsync<List<DeviceDto>>();
        Assert.Single(devices);
    }
}
