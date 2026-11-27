using Messenger.Application.Common;
using Messenger.Application.Media;
using Messenger.Domain.Messaging;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Messenger.Infrastructure.Media;

public sealed class MediaProcessor(IOptions<MediaOptions> options) : IMediaProcessor
{
    private static Error Invalid(string message) => new(ErrorCode.Validation, message);

    public async Task<Result<ProcessedMedia>> ProcessAsync(Stream input, string fileName, CancellationToken ct)
    {
        var limit = options.Value.MaxBytes;
        var bytes = await ReadLimitedAsync(input, limit, ct);
        if (bytes is null)
        {
            return Invalid($"Die Datei ist zu groß. Erlaubt sind bis zu {FormatMegabytes(limit)}.");
        }

        if (bytes.Length == 0)
        {
            return Invalid("Die Datei ist leer.");
        }

        if (MediaDetector.Detect(bytes, fileName) is not { } type)
        {
            return Invalid("Dieser Dateityp ist nicht erlaubt. Erlaubt sind Bilder, PDF, Text, CSV und Office-Dokumente.");
        }

        var name = MediaDetector.SafeName(fileName, type, MessageAttachment.FileNameMaxLength);
        return type.IsImage
            ? ProcessImage(bytes, name, type)
            : new ProcessedMedia(name, type.ContentType, AttachmentKind.File, bytes, null, null, null);
    }

    /// <summary>Liest höchstens <paramref name="limit"/> Byte. Bei mehr kommt <c>null</c>, ohne den Rest zu lesen.</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream input, long limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string FormatMegabytes(long bytes) => $"{bytes / 1024d / 1024d:0.#} MB".Replace('.', ',');

    private Result<ProcessedMedia> ProcessImage(byte[] bytes, string name, DetectedType type)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return Invalid("Dieses Bild lässt sich nicht lesen.");
        }

        // Die Abmessungen stehen im Dateikopf. So lässt sich ein Riesenbild abweisen, bevor es entpackt wird.
        if ((long)codec.Info.Width * codec.Info.Height > options.Value.MaxPixels)
        {
            return Invalid("Das Bild hat zu viele Bildpunkte. Bitte verkleinere es.");
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return Invalid("Dieses Bild lässt sich nicht lesen.");
        }

        // Bei unveränderter Lage gibt Orient das Original zurück. Doppeltes Freigeben ist bei Skia unschädlich.
        using var oriented = Orient(decoded, codec.EncodedOrigin);

        // Animierte GIFs bleiben unverändert, sonst ginge die Animation verloren. Sie enthalten keine Ortsangaben.
        var content = type.ContentType == "image/gif" ? bytes : Encode(oriented, type.ContentType);
        if (content is null)
        {
            return Invalid("Dieses Bild lässt sich nicht verarbeiten.");
        }

        return new ProcessedMedia(
            name, type.ContentType, AttachmentKind.Image, content, Thumbnail(oriented), oriented.Width, oriented.Height);
    }

    /// <summary>
    /// Kodiert das Bild neu. Dabei fallen alle Metadaten weg (Aufnahmeort, Gerät, Zeitpunkt), die in Fotos stecken und die
    /// niemand in einem Chat mitsenden will. Die Drehung aus den Metadaten ist vorher angewendet.
    /// </summary>
    private static byte[]? Encode(SKBitmap bitmap, string contentType)
    {
        using var image = SKImage.FromBitmap(bitmap);
        var (format, quality) = contentType switch
        {
            "image/jpeg" => (SKEncodedImageFormat.Jpeg, 92),
            "image/webp" => (SKEncodedImageFormat.Webp, 92),
            _ => (SKEncodedImageFormat.Png, 100),
        };
        using var encoded = image.Encode(format, quality);
        return encoded?.ToArray();
    }

    private byte[]? Thumbnail(SKBitmap source)
    {
        var longest = Math.Max(source.Width, source.Height);
        var target = options.Value.ThumbnailPixels;
        var scale = longest > target ? (double)target / longest : 1d;
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));

        using var small = scale < 1d
            ? source.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            : source.Copy();
        if (small is null)
        {
            return null;
        }

        using var image = SKImage.FromBitmap(small);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, 80);
        return encoded?.ToArray();
    }

    /// <summary>Dreht und spiegelt das Bild so, wie es die Kamera in den Metadaten vermerkt hat (acht mögliche Lagen).</summary>
    internal static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft)
        {
            return source;
        }

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;
        var result = new SKBitmap(width, height, source.ColorType, source.AlphaType);
        using (var canvas = new SKCanvas(result))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.SetMatrix(origin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
                _ => SKMatrix.Identity,
            });
            canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), null);
        }

        return result;
    }
}
