namespace Messenger.Infrastructure.Push;

/// <summary>
/// Einstellungen für Web Push (Abschnitt „Push“). Ohne Schlüssel ist Push aus. Die Schlüssel erzeugt
/// <c>npm run push:keys</c> und legt sie als Benutzergeheimnis ab. Der private Schlüssel gehört nie ins Repository.
/// </summary>
public sealed class PushOptions
{
    public const string SectionName = "Push";

    /// <summary>Öffentlicher VAPID-Schlüssel (base64url, 65 Byte).</summary>
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>Privater VAPID-Schlüssel (base64url, 32 Byte).</summary>
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>
    /// Wer den Dienst betreibt, als <c>mailto:</c> oder https-Adresse. Push-Dienste verlangen eine Kontaktangabe, um bei
    /// Problemen jemanden zu erreichen. Lokal genügt die Vorgabe.
    /// </summary>
    public string Subject { get; set; } = "https://localhost";

    /// <summary>Wie lange ein Push-Dienst eine Mitteilung für ein ausgeschaltetes Gerät aufhebt.</summary>
    public int TimeToLiveSeconds { get; set; } = 3600;

    /// <summary>
    /// Welchen Push-Diensten der Server Mitteilungen schickt (Endsilben der Host-Namen). Das Abonnement liefert der Browser,
    /// die Adresse darin darf nie auf beliebige Server zeigen (der Server würde sonst fremde Adressen aufrufen).
    /// </summary>
    public string[] AllowedHosts { get; set; } =
    [
        "fcm.googleapis.com",
        "android.googleapis.com",
        "push.services.mozilla.com",
        "push.apple.com",
        "notify.windows.com",
    ];

    public bool Enabled => !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}
