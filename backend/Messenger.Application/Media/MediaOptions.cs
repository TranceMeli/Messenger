namespace Messenger.Application.Media;

/// <summary>Einstellungen für Anhänge (Konfigurationsabschnitt „Media“).</summary>
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    /// <summary>Wo die Dateien liegen. Relativ zum Inhaltsordner der API, in Docker ein Volume.</summary>
    public string RootPath { get; set; } = "media";

    /// <summary>Größte erlaubte Datei in Byte (Vorgabe 10 MB).</summary>
    public long MaxBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Längste Seite des Vorschaubilds in Pixeln.</summary>
    public int ThumbnailPixels { get; set; } = 480;

    /// <summary>
    /// Höchstzahl an Bildpunkten. Eine kleine Datei kann ein riesiges Bild enthalten, dessen Entpacken den Speicher füllt.
    /// </summary>
    public long MaxPixels { get; set; } = 40_000_000;
}
