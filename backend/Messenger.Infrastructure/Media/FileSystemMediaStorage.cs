using System.Text.RegularExpressions;
using Messenger.Application.Media;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Media;

/// <summary>
/// Legt Anhänge im Dateisystem ab. Schlüssel sehen immer aus wie <c>2026/11/&lt;32 Hexzeichen&gt;</c> (mit Endung
/// <c>.thumb</c> für Vorschaubilder). Alles andere wird abgelehnt, damit kein Schlüssel je aus dem Medienordner hinausführt.
/// </summary>
public sealed partial class FileSystemMediaStorage(IOptions<MediaOptions> options, IHostEnvironment environment) : IMediaStorage
{
    [GeneratedRegex(@"^\d{4}/\d{2}/[0-9a-f]{32}(\.thumb)?$")]
    private static partial Regex KeyPattern();

    private string Root
    {
        get
        {
            var path = options.Value.RootPath;
            return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(environment.ContentRootPath, path));
        }
    }

    /// <summary>Ein neuer Schlüssel für eine Datei dieses Zeitpunkts.</summary>
    public static string NewKey(DateTime now) => $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}";

    private string Resolve(string key)
    {
        if (!KeyPattern().IsMatch(key))
        {
            throw new ArgumentException("Ungültiger Speicherschlüssel.", nameof(key));
        }

        var full = Path.GetFullPath(Path.Combine(Root, key));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Ungültiger Speicherschlüssel.", nameof(key));
        }

        return full;
    }

    public async Task SaveAsync(string key, byte[] content, CancellationToken ct)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Erst in eine Nebendatei, dann umbenennen: Ein Abbruch hinterlässt keine halbe Datei unter dem echten Namen.
        var temp = path + ".tmp";
        await File.WriteAllBytesAsync(temp, content, ct);
        File.Move(temp, path, overwrite: true);
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct)
    {
        var path = Resolve(key);
        return Task.FromResult<Stream?>(File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan)
            : null);
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var path = Resolve(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }
}
