using System.Net;
using System.Security.Cryptography;
using Messenger.Application.Push;
using Messenger.Infrastructure.Push;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Messenger.Tests.Messaging;

/// <summary>
/// Der echte Versand (ADR-007, Schritt 7) gegen einen kleinen Push-Dienst auf diesem Rechner: Prüft die Anfrage (VAPID,
/// Verschlüsselung, Lebensdauer) und die Übersetzung der Antworten. Ins Internet geht dabei nichts.
/// </summary>
public sealed class WebPushSenderTests : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _prefix;
    private HttpStatusCode _answer = HttpStatusCode.Created;
    private HttpListenerRequest? _last;
    private byte[] _body = [];

    public WebPushSenderTests()
    {
        // Einen freien Port suchen: Ein kurz geöffneter Socket nennt ihn.
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _prefix = $"http://localhost:{port}/";
        _listener.Prefixes.Add(_prefix);
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (_listener.IsListening)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    _last = context.Request;
                    using var buffer = new MemoryStream();
                    await context.Request.InputStream.CopyToAsync(buffer);
                    _body = buffer.ToArray();
                    context.Response.StatusCode = (int)_answer;
                    context.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }
            }
        });
    }

    public void Dispose() => _listener.Close();

    private static PushOptions Options()
    {
        var keys = WebPush.VapidHelper.GenerateVapidKeys();
        return new PushOptions { PublicKey = keys.PublicKey, PrivateKey = keys.PrivateKey, Subject = "https://localhost", TimeToLiveSeconds = 1234 };
    }

    /// <summary>Ein Abonnement, wie ein Browser es anlegt: öffentlicher Schlüssel (65 Byte) und Geheimnis (16 Byte).</summary>
    private PushTarget Target()
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdh.ExportParameters(false);
        var key = new byte[65];
        key[0] = 4;
        p.Q.X!.CopyTo(key, 1);
        p.Q.Y!.CopyTo(key, 33);
        return new PushTarget(_prefix + "push/abc", Base64Url(key), Base64Url(RandomNumberGenerator.GetBytes(16)));
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private WebPushSender Sender(PushOptions options) => new(Microsoft.Extensions.Options.Options.Create(options), NullLogger<WebPushSender>.Instance);

    [Fact]
    public async Task A_message_is_sent_encrypted_with_vapid_and_a_lifetime()
    {
        var options = Options();
        using var sender = Sender(options);

        var outcome = await sender.SendAsync(Target(), new PushPayload("message", "Neue Nachricht in Gruppe", Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(PushOutcome.Delivered, outcome);
        Assert.Equal("POST", _last!.HttpMethod);
        // Das ältere, von Chrome, Firefox und Edge verstandene Format der Bibliothek (VAPID-Entwurf mit "aesgcm"). Safari
        // erwartet die neuen RFCs (8291/8292) und ist damit ungeprüft, siehe messaging.md.
        Assert.StartsWith("WebPush ", _last.Headers["Authorization"]);
        Assert.Contains($"p256ecdsa={options.PublicKey}", _last.Headers["Crypto-Key"]);
        Assert.Equal("aesgcm", _last.Headers["Content-Encoding"]);
        Assert.Equal("1234", _last.Headers["TTL"]);
        // Der Inhalt ist verschlüsselt: Weder der Titel noch der Chat steht im Klartext in der Anfrage.
        var raw = System.Text.Encoding.UTF8.GetString(_body);
        Assert.DoesNotContain("Neue Nachricht", raw);
        Assert.NotEmpty(_body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone, PushOutcome.Gone)]
    [InlineData(HttpStatusCode.NotFound, PushOutcome.Gone)]
    [InlineData(HttpStatusCode.InternalServerError, PushOutcome.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, PushOutcome.Failed)]
    [InlineData(HttpStatusCode.Accepted, PushOutcome.Delivered)]
    public async Task The_answer_of_the_push_service_decides_what_happens_to_the_subscription(HttpStatusCode answer, PushOutcome expected)
    {
        _answer = answer;
        using var sender = Sender(Options());

        var outcome = await sender.SendAsync(Target(), new PushPayload("test", "Test", null), CancellationToken.None);

        Assert.Equal(expected, outcome);
    }

    [Fact]
    public async Task An_unreachable_push_service_is_a_failure_not_an_exception()
    {
        _listener.Close();
        using var sender = Sender(Options());

        var outcome = await sender.SendAsync(Target(), new PushPayload("test", "Test", null), CancellationToken.None);

        Assert.Equal(PushOutcome.Failed, outcome);
    }
}
