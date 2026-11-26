namespace Messenger.Application.Auth;

/// <summary>Zentrale Grenzwerte der Authentifizierung, geteilt von Validierung und Identity-Konfiguration.</summary>
public static class AuthPolicy
{
    public const int PasswordMinLength = 10;
    public const int DeviceIdentifierMaxLength = 100;
    public const int DeviceNameMaxLength = 80;
}
