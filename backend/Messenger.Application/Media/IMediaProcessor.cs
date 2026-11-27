using Messenger.Application.Common;
using Messenger.Domain.Messaging;

namespace Messenger.Application.Media;

/// <summary>Eine geprüfte Datei, bereit zum Speichern.</summary>
/// <param name="FileName">Bereinigter Name mit der Endung, die zum erkannten Typ passt.</param>
/// <param name="Content">Bei Bildern ohne Metadaten (Ort, Gerät) und richtig gedreht neu kodiert.</param>
/// <param name="Thumbnail">Nur bei Bildern.</param>
public sealed record ProcessedMedia(
    string FileName, string ContentType, AttachmentKind Kind, byte[] Content, byte[]? Thumbnail, int? Width, int? Height);

/// <summary>
/// Prüft und bereinigt eine hochgeladene Datei. Der Typ wird aus dem Inhalt erkannt, nie aus Endung oder Angabe des
/// Absenders. Nicht erlaubte oder beschädigte Dateien liefern eine verständliche Fehlermeldung.
/// </summary>
public interface IMediaProcessor
{
    Task<Result<ProcessedMedia>> ProcessAsync(Stream input, string fileName, CancellationToken ct);
}
