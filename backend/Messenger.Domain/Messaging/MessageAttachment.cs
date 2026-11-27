namespace Messenger.Domain.Messaging;

public enum AttachmentKind
{
    /// <summary>Ein Bild mit Vorschau, das der Chat direkt anzeigt.</summary>
    Image = 0,

    /// <summary>Ein Dokument oder eine andere erlaubte Datei, die zum Herunterladen angeboten wird.</summary>
    File = 1,
}

/// <summary>
/// Der Anhang einer Nachricht. Höchstens einer je Nachricht. Die Datei selbst liegt nicht in der Datenbank, sondern im
/// Medienspeicher (<c>IMediaStorage</c>), hier stehen nur Verweis und Angaben, die der Server selbst ermittelt hat.
/// Beim Löschen der Nachricht verschwinden Datei und Zeile.
/// </summary>
public class MessageAttachment
{
    public const int FileNameMaxLength = 120;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MessageId { get; set; }

    /// <summary>Bereinigter Name. Nie der Pfad auf dem Server, nie ein ungeprüfter Name des Absenders.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Aus dem Inhalt erkannt, nicht aus Endung oder Angabe des Absenders.</summary>
    public string ContentType { get; set; } = string.Empty;

    public AttachmentKind Kind { get; set; }
    public long SizeBytes { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }

    /// <summary>Schlüssel im Medienspeicher. Wird vom Server erzeugt und enthält nichts vom Absender.</summary>
    public string StorageKey { get; set; } = string.Empty;

    public string? ThumbnailKey { get; set; }
    public DateTime CreatedAt { get; set; }

    public Message? Message { get; set; }
}
