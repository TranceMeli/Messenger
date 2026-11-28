using Messenger.Application.Common;

namespace Messenger.Application.Profiles;

/// <summary>Die Datenschutz-Einstellungen eines Nutzers. Die Vorgabe für alles ist „an“.</summary>
public sealed record SettingsDto(bool SendReadReceipts, bool SendTyping);

public sealed record UpdateSettingsRequest(bool SendReadReceipts, bool SendTyping);

public interface ISettingsService
{
    Task<SettingsDto> GetAsync(Guid userId, CancellationToken ct);

    /// <summary>Speichert die Einstellungen und gibt den neuen Stand zurück.</summary>
    Task<Result<SettingsDto>> UpdateAsync(Guid userId, UpdateSettingsRequest request, CancellationToken ct);
}
