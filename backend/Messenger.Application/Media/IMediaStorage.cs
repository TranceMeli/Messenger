namespace Messenger.Application.Media;

/// <summary>
/// Der Ort, an dem Anhänge liegen. Umgesetzt ist das Dateisystem. Ein anderer Speicher (etwa S3) ersetzt nur diese
/// Schnittstelle. Schlüssel erzeugt immer der Server.
/// </summary>
public interface IMediaStorage
{
    Task SaveAsync(string key, byte[] content, CancellationToken ct);

    /// <summary>Öffnet die Datei zum Lesen oder gibt <c>null</c> zurück, wenn es sie nicht gibt.</summary>
    Task<Stream?> OpenReadAsync(string key, CancellationToken ct);

    /// <summary>Löscht die Datei. Eine fehlende Datei ist kein Fehler.</summary>
    Task DeleteAsync(string key, CancellationToken ct);
}
