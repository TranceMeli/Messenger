using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Messenger.Tests.Infrastructure;

public sealed record AuthBody(string AccessToken, int ExpiresIn, UserBody User, Guid DeviceId, string? RefreshToken);

public sealed record UserBody(Guid Id, string Email, string DisplayName, bool IsAppModerator = false);

public static class TestClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public const string Password = "Sup3rGeheim-Passwort";

    public static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.test";

    public static object RegisterPayload(string email, string platform = "Web", string? deviceId = null,
        string password = Password) => new
        {
            email,
            password,
            displayName = "Testperson",
            platform,
            deviceIdentifier = deviceId ?? Guid.NewGuid().ToString(),
            deviceName = "Test-Gerät",
        };

    public static object LoginPayload(string email, string password = Password, string platform = "Web",
        string deviceId = "device-1") => new
        {
            email,
            password,
            platform,
            deviceIdentifier = deviceId,
            deviceName = "Test-Gerät",
        };

    public static Task<HttpResponseMessage> PostAsync(this HttpClient client, string url, object? body = null) =>
        client.PostAsJsonAsync(url, body ?? new { }, Json);

    /// <summary>Refresh/Logout senden wie das echte Frontend den CSRF-Header mit.</summary>
    public static Task<HttpResponseMessage> PostWithCsrfAsync(this HttpClient client, string url, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body ?? new { }, options: Json),
        };
        request.Headers.Add(ApiFactory.Csrf, "1");
        request.Headers.Add("Origin", "http://localhost:5173");
        return client.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(Json);
        return value ?? throw new InvalidOperationException("Leere Antwort.");
    }

    public static void Authorize(this HttpClient client, string accessToken) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    /// <summary>Liest den Wert und die Attribute des Refresh-Cookies aus der Antwort.</summary>
    public static string? SetCookieHeader(this HttpResponseMessage response, string name = "weeoo_rt") =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    public static string CookieValue(string setCookie) =>
        setCookie.Split(';')[0].Split('=', 2)[1];
}
