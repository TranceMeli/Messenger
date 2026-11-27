using System.IO.Compression;
using System.Text;

namespace Messenger.Infrastructure.Media;

/// <summary>Ein erkannter, erlaubter Dateityp.</summary>
internal sealed record DetectedType(string ContentType, string Extension, bool IsImage, string[] AllowedExtensions);

/// <summary>
/// Erkennt den Typ einer Datei an ihrem Inhalt. Die Endung zählt nur als Zusatz, ein Programm mit der Endung „.jpg“
/// bleibt ein Programm. Erlaubt sind Bilder (JPEG, PNG, GIF, WebP), PDF, Textdateien (.txt, .csv) und Office-Dokumente
/// (.docx, .xlsx, .pptx). Alles andere ist verboten, auch SVG und HTML, weil sie Skripte enthalten können.
/// </summary>
internal static class MediaDetector
{
    private static readonly DetectedType Jpeg = new("image/jpeg", "jpg", true, ["jpg", "jpeg"]);
    private static readonly DetectedType Png = new("image/png", "png", true, ["png"]);
    private static readonly DetectedType Gif = new("image/gif", "gif", true, ["gif"]);
    private static readonly DetectedType WebP = new("image/webp", "webp", true, ["webp"]);
    private static readonly DetectedType Pdf = new("application/pdf", "pdf", false, ["pdf"]);
    private static readonly DetectedType Docx = new("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx", false, ["docx"]);
    private static readonly DetectedType Xlsx = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx", false, ["xlsx"]);
    private static readonly DetectedType Pptx = new("application/vnd.openxmlformats-officedocument.presentationml.presentation", "pptx", false, ["pptx"]);
    private static readonly DetectedType Text = new("text/plain; charset=utf-8", "txt", false, ["txt"]);
    private static readonly DetectedType Csv = new("text/csv; charset=utf-8", "csv", false, ["csv"]);

    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    public static DetectedType? Detect(byte[] bytes, string fileName)
    {
        if (bytes.Length < 4)
        {
            return IsPlainText(bytes) ? TextTypeFor(fileName) : null;
        }

        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return Jpeg;
        if (StartsWith(bytes, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)) return Png;
        if (StartsWithAscii(bytes, 0, "GIF87a") || StartsWithAscii(bytes, 0, "GIF89a")) return Gif;
        if (bytes.Length >= 12 && StartsWithAscii(bytes, 0, "RIFF") && StartsWithAscii(bytes, 8, "WEBP")) return WebP;
        if (StartsWithAscii(bytes, 0, "%PDF-")) return Pdf;
        if (bytes[0] == 0x50 && bytes[1] == 0x4B && bytes[2] == 0x03 && bytes[3] == 0x04) return DetectOffice(bytes);

        return IsPlainText(bytes) ? TextTypeFor(fileName) : null;
    }

    /// <summary>Ein Office-Dokument ist ein ZIP mit bekannten Teilen. Ein beliebiges ZIP ist nicht erlaubt.</summary>
    private static DetectedType? DetectOffice(byte[] bytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!names.Contains("[Content_Types].xml"))
            {
                return null;
            }

            if (names.Contains("word/document.xml")) return Docx;
            if (names.Contains("xl/workbook.xml")) return Xlsx;
            if (names.Contains("ppt/presentation.xml")) return Pptx;
            return null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Text ist erlaubt, aber nur als .txt oder .csv. Skripte, HTML und Konfigurationen sind es auch, wenn sie Text sind.</summary>
    private static DetectedType? TextTypeFor(string fileName)
    {
        var extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        return extension switch
        {
            "txt" => Text,
            "csv" => Csv,
            _ => null,
        };
    }

    private static bool IsPlainText(byte[] bytes)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        // Steuerzeichen außer Tabulator, Zeilenumbruch und Seitenvorschub deuten auf Binärdaten hin.
        return !text.Any(c => c < ' ' && c is not ('\t' or '\n' or '\r' or '\f'));
    }

    /// <summary>
    /// Ein anzeigbarer Dateiname: ohne Pfad, ohne Steuer- und Sonderzeichen, mit der Endung des erkannten Typs. Ist die
    /// Endung des Absenders eine gültige für diesen Typ (etwa „jpeg“ für JPEG), bleibt sie.
    /// </summary>
    public static string SafeName(string? fileName, DetectedType type, int maxLength)
    {
        var name = fileName ?? string.Empty;
        // Beide Trenner entfernen, egal von welchem System der Name stammt.
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot] : name;
        var extension = dot > 0 ? name[(dot + 1)..].ToLowerInvariant() : string.Empty;

        var cleaned = new StringBuilder();
        foreach (var c in stem)
        {
            cleaned.Append(char.IsControl(c) || "<>:\"/\\|?*".Contains(c) ? '_' : c);
        }

        var safeStem = cleaned.ToString().Trim().Trim('.').Trim();
        if (safeStem.Length == 0)
        {
            safeStem = "Datei";
        }

        var finalExtension = type.AllowedExtensions.Contains(extension) ? extension : type.Extension;
        var room = Math.Max(1, maxLength - finalExtension.Length - 1);
        if (safeStem.Length > room)
        {
            safeStem = safeStem[..room].TrimEnd();
        }

        return $"{safeStem}.{finalExtension}";
    }

    private static bool StartsWith(byte[] bytes, params byte[] prefix) =>
        bytes.Length >= prefix.Length && bytes.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    private static bool StartsWithAscii(byte[] bytes, int offset, string text) =>
        bytes.Length >= offset + text.Length && Encoding.ASCII.GetBytes(text).AsSpan().SequenceEqual(bytes.AsSpan(offset, text.Length));
}
