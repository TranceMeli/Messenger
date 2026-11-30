using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Messenger.Application.Media;
using Messenger.Application.Messaging;
using Messenger.Application.Safety;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Media;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Messenger.Tests.Messaging;

/// <summary>Erzeugt echte kleine Dateien für die Tests.</summary>
internal static class Samples
{
    public static byte[] Bitmap(int width, int height, SKEncodedImageFormat format, int quality = 90)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.CornflowerBlue);
            using var paint = new SKPaint { Color = SKColors.OrangeRed };
            canvas.DrawRect(0, 0, width / 4f, height / 4f, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(format, quality).ToArray();
    }

    public static byte[] Png(int width = 64, int height = 32) => Bitmap(width, height, SKEncodedImageFormat.Png);

    public static byte[] Jpeg(int width = 64, int height = 32) => Bitmap(width, height, SKEncodedImageFormat.Jpeg);

    public static byte[] WebP(int width = 64, int height = 32) => Bitmap(width, height, SKEncodedImageFormat.Webp);

    /// <summary>Ein GIF aus dem Standard: ein Pixel, gültig und klein.</summary>
    public static byte[] Gif() => Convert.FromBase64String("R0lGODlhAQABAIAAAP///wAAACH5BAEAAAAALAAAAAABAAEAAAICRAEAOw==");

    public static byte[] Pdf() => Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n");

    public static byte[] Office(string mainPart)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in new[] { "[Content_Types].xml", mainPart })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("<x/>");
            }
        }

        return stream.ToArray();
    }

    public static byte[] PlainZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("lies-mich.txt").Open());
            writer.Write("Hallo");
        }

        return stream.ToArray();
    }

    /// <summary>Ein Windows-Programm: beginnt mit „MZ“.</summary>
    public static byte[] Exe() => [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00];

    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>
    /// Fügt einem JPEG einen EXIF-Block mit Aufnahmeort-Markierung und Drehung ein. Die Drehung steht als Zahl 1 bis 8
    /// im Block, „GPS-Kennung“ ist eine gut auffindbare Zeichenkette, an der sich prüfen lässt, ob sie noch da ist.
    /// </summary>
    public static byte[] WithExif(byte[] jpeg, int orientation)
    {
        var tiff = new List<byte>
        {
            0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, // „II“, 42, Offset der ersten Liste
            0x01, 0x00, // eine Eintragung
            0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, 0x00, 0x00, 0x00, // Tag 0x0112 (Drehung), Typ SHORT
            0x00, 0x00, 0x00, 0x00, // Ende der Liste
        };
        tiff.AddRange(Encoding.ASCII.GetBytes("GPS-Kennung-48.1351N-11.5820E"));
        var payload = Encoding.ASCII.GetBytes("Exif\0\0").Concat(tiff).ToArray();
        var length = payload.Length + 2;
        var result = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)(length & 0xFF) };
        result.AddRange(payload);
        result.AddRange(jpeg.Skip(2));
        return result.ToArray();
    }
}

/// <summary>Die Erkennung von Dateitypen, ohne Server.</summary>
public class MediaDetectorTests
{
    private static string? TypeOf(byte[] bytes, string name) => MediaDetector.Detect(bytes, name)?.ContentType;

    [Fact]
    public void Images_documents_and_text_are_recognised_from_their_content()
    {
        Assert.Equal("image/png", TypeOf(Samples.Png(), "x.png"));
        Assert.Equal("image/jpeg", TypeOf(Samples.Jpeg(), "x.jpg"));
        Assert.Equal("image/webp", TypeOf(Samples.WebP(), "x.webp"));
        Assert.Equal("image/gif", TypeOf(Samples.Gif(), "x.gif"));
        Assert.Equal("application/pdf", TypeOf(Samples.Pdf(), "x.pdf"));
        Assert.StartsWith("text/plain", TypeOf(Samples.Text("Hallo Welt\nZweite Zeile"), "notiz.txt"));
        Assert.StartsWith("text/csv", TypeOf(Samples.Text("a;b\n1;2"), "tabelle.csv"));
        Assert.Contains("wordprocessingml", TypeOf(Samples.Office("word/document.xml"), "a.docx"));
        Assert.Contains("spreadsheetml", TypeOf(Samples.Office("xl/workbook.xml"), "a.xlsx"));
        Assert.Contains("presentationml", TypeOf(Samples.Office("ppt/presentation.xml"), "a.pptx"));
    }

    [Fact]
    public void The_extension_does_not_decide_a_program_named_jpg_stays_a_program()
    {
        Assert.Null(MediaDetector.Detect(Samples.Exe(), "urlaub.jpg"));
        Assert.Null(MediaDetector.Detect(Samples.Exe(), "dokument.pdf"));
        // Umgekehrt zählt der Inhalt: Ein echtes PNG mit falscher Endung bleibt ein PNG.
        Assert.Equal("image/png", TypeOf(Samples.Png(), "foto.dat"));
    }

    [Theory]
    [InlineData("<html><script>alert(1)</script></html>", "seite.html")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>", "bild.svg")]
    [InlineData("alert(1)", "skript.js")]
    [InlineData("echo hallo", "start.sh")]
    [InlineData("Hallo", "ohneendung")]
    public void Text_that_can_run_as_code_is_refused_whatever_it_looks_like(string content, string name)
    {
        Assert.Null(MediaDetector.Detect(Samples.Text(content), name));
    }

    [Fact]
    public void An_html_page_named_txt_is_just_text_but_harmless_because_it_is_served_as_text_plain()
    {
        // Die Auslieferung als text/plain mit nosniff verhindert die Ausführung (siehe API-Test).
        Assert.StartsWith("text/plain", TypeOf(Samples.Text("<html>Hallo</html>"), "seite.txt"));
    }

    [Fact]
    public void Archives_that_are_not_office_documents_are_refused()
    {
        Assert.Null(MediaDetector.Detect(Samples.PlainZip(), "archiv.zip"));
        Assert.Null(MediaDetector.Detect(Samples.PlainZip(), "dokument.docx"));
    }

    [Fact]
    public void Binary_junk_is_refused_and_broken_zip_headers_do_not_crash()
    {
        Assert.Null(MediaDetector.Detect([0x00, 0x01, 0x02, 0x03, 0x04, 0x05], "x.txt"));
        Assert.Null(MediaDetector.Detect([0x50, 0x4B, 0x03, 0x04, 0x99, 0x99, 0x99], "x.docx"));
    }

    [Theory]
    [InlineData("urlaub.jpg", "urlaub.jpg")]
    [InlineData("urlaub.jpeg", "urlaub.jpeg")]
    [InlineData("urlaub.JPG", "urlaub.jpg")]
    [InlineData("urlaub.exe", "urlaub.jpg")]
    [InlineData("urlaub", "urlaub.jpg")]
    [InlineData("../../etc/passwd", "passwd.jpg")]
    [InlineData("C:\\Users\\Ich\\Bilder\\strand.png", "strand.jpg")]
    [InlineData("a<b>c:d\"e|f?.jpg", "a_b_c_d_e_f_.jpg")]
    [InlineData("   ", "Datei.jpg")]
    [InlineData("....jpg", "Datei.jpg")]
    public void File_names_are_cleaned_and_get_the_extension_of_the_detected_type(string given, string expected)
    {
        var jpeg = MediaDetector.Detect(Samples.Jpeg(), "x.jpg")!;

        Assert.Equal(expected, MediaDetector.SafeName(given, jpeg, 120));
    }

    [Fact]
    public void Control_characters_and_long_names_are_cut()
    {
        var jpeg = MediaDetector.Detect(Samples.Jpeg(), "x.jpg")!;

        var name = MediaDetector.SafeName("a\u0000b\nc" + new string('x', 300) + ".jpg", jpeg, 120);

        Assert.DoesNotContain('\0', name);
        Assert.DoesNotContain('\n', name);
        Assert.True(name.Length <= 120);
        Assert.EndsWith(".jpg", name);
    }
}

/// <summary>Bildverarbeitung: Metadaten entfernen, Drehung anwenden, Vorschau, Grenzen.</summary>
public class MediaProcessorTests
{
    private static MediaProcessor Processor(Action<MediaOptions>? configure = null)
    {
        var options = new MediaOptions();
        configure?.Invoke(options);
        return new MediaProcessor(Options.Create(options));
    }

    private static Task<Messenger.Application.Common.Result<ProcessedMedia>> Process(MediaProcessor p, byte[] bytes, string name) =>
        p.ProcessAsync(new MemoryStream(bytes), name, CancellationToken.None);

    [Fact]
    public async Task An_image_gets_its_size_a_thumbnail_and_a_clean_name()
    {
        var result = await Process(Processor(), Samples.Png(800, 400), "Mein Foto.png");

        Assert.True(result.IsSuccess);
        var media = result.Value;
        Assert.Equal(("image/png", AttachmentKind.Image, 800, 400), (media.ContentType, media.Kind, media.Width, media.Height));
        Assert.Equal("Mein Foto.png", media.FileName);
        Assert.NotNull(media.Thumbnail);
        using var thumb = SKBitmap.Decode(media.Thumbnail!);
        Assert.Equal(480, thumb.Width);
        Assert.Equal(240, thumb.Height);
    }

    [Fact]
    public async Task A_small_image_is_not_enlarged_for_the_thumbnail()
    {
        var result = await Process(Processor(), Samples.Png(100, 50), "klein.png");

        using var thumb = SKBitmap.Decode(result.Value.Thumbnail!);
        Assert.Equal((100, 50), (thumb.Width, thumb.Height));
    }

    [Fact]
    public async Task The_thumbnail_size_is_configurable()
    {
        var result = await Process(Processor(o => o.ThumbnailPixels = 100), Samples.Jpeg(400, 200), "x.jpg");

        using var thumb = SKBitmap.Decode(result.Value.Thumbnail!);
        Assert.Equal(100, thumb.Width);
    }

    [Fact]
    public async Task Location_and_other_metadata_are_removed_from_photos()
    {
        var withExif = Samples.WithExif(Samples.Jpeg(64, 32), orientation: 1);
        Assert.Contains("GPS-Kennung", Encoding.ASCII.GetString(withExif));

        var result = await Process(Processor(), withExif, "foto.jpg");

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain("GPS-Kennung", Encoding.ASCII.GetString(result.Value.Content));
        Assert.DoesNotContain("Exif", Encoding.ASCII.GetString(result.Value.Content));
    }

    [Theory]
    [InlineData(1, 64, 32)]
    [InlineData(2, 64, 32)]
    [InlineData(3, 64, 32)]
    [InlineData(4, 64, 32)]
    [InlineData(5, 32, 64)]
    [InlineData(6, 32, 64)]
    [InlineData(7, 32, 64)]
    [InlineData(8, 32, 64)]
    public async Task The_rotation_from_the_camera_is_applied_so_the_picture_stands_upright(int orientation, int width, int height)
    {
        var result = await Process(Processor(), Samples.WithExif(Samples.Jpeg(64, 32), orientation), "foto.jpg");

        Assert.True(result.IsSuccess);
        Assert.Equal((width, height), (result.Value.Width, result.Value.Height));
        using var stored = SKBitmap.Decode(result.Value.Content);
        Assert.Equal((width, height), (stored.Width, stored.Height));
    }

    [Fact]
    public async Task An_animated_gif_stays_untouched_but_gets_a_thumbnail()
    {
        var gif = Samples.Gif();

        var result = await Process(Processor(), gif, "tanz.gif");

        Assert.True(result.IsSuccess);
        Assert.Equal(gif, result.Value.Content);
        Assert.NotNull(result.Value.Thumbnail);
    }

    [Fact]
    public async Task A_document_is_kept_as_it_is_without_a_thumbnail()
    {
        var pdf = Samples.Pdf();

        var result = await Process(Processor(), pdf, "Plan.pdf");

        Assert.Equal((AttachmentKind.File, "application/pdf", null), (result.Value.Kind, result.Value.ContentType, result.Value.Thumbnail));
        Assert.Equal(pdf, result.Value.Content);
        Assert.Null(result.Value.Width);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_refused_with_the_limit_in_the_message()
    {
        var result = await Process(Processor(o => o.MaxBytes = 2048), new byte[3000], "x.png");

        Assert.False(result.IsSuccess);
        Assert.Contains("zu groß", result.Error!.Message);
        Assert.Contains("MB", result.Error.Message);
    }

    [Fact]
    public async Task A_file_exactly_at_the_limit_is_accepted()
    {
        var pdf = Samples.Pdf();

        var result = await Process(Processor(o => o.MaxBytes = pdf.Length), pdf, "x.pdf");

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Empty_files_are_refused()
    {
        var result = await Process(Processor(), [], "leer.png");

        Assert.False(result.IsSuccess);
        Assert.Contains("leer", result.Error!.Message);
    }

    [Fact]
    public async Task A_program_in_disguise_is_refused_with_a_clear_message()
    {
        var result = await Process(Processor(), Samples.Exe(), "urlaub.jpg");

        Assert.False(result.IsSuccess);
        Assert.Contains("nicht erlaubt", result.Error!.Message);
    }

    [Fact]
    public async Task A_broken_image_with_a_valid_header_is_refused_not_stored()
    {
        var broken = Samples.Png().Take(40).ToArray();

        var result = await Process(Processor(), broken, "kaputt.png");

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task An_image_with_too_many_pixels_is_refused_before_it_is_unpacked()
    {
        var result = await Process(Processor(o => o.MaxPixels = 1000), Samples.Png(100, 100), "gross.png");

        Assert.False(result.IsSuccess);
        Assert.Contains("Bildpunkte", result.Error!.Message);
    }
}

/// <summary>Der Speicher im Dateisystem.</summary>
public class FileSystemMediaStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"weeoo-storage-{Guid.NewGuid():N}");
    private readonly FileSystemMediaStorage _storage;

    public FileSystemMediaStorageTests()
    {
        _storage = new FileSystemMediaStorage(
            Options.Create(new MediaOptions { RootPath = _root }), new FakeEnvironment());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class FakeEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    [Fact]
    public async Task A_saved_file_can_be_read_back_and_deleted_and_deleting_twice_is_fine()
    {
        var key = FileSystemMediaStorage.NewKey(new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));

        await _storage.SaveAsync(key, [1, 2, 3], default);
        await using (var stream = (await _storage.OpenReadAsync(key, default))!)
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            Assert.Equal([1, 2, 3], copy.ToArray());
        }

        await _storage.DeleteAsync(key, default);
        await _storage.DeleteAsync(key, default);
        Assert.Null(await _storage.OpenReadAsync(key, default));
    }

    [Fact]
    public async Task Keys_are_sorted_by_year_and_month()
    {
        var key = FileSystemMediaStorage.NewKey(new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
        await _storage.SaveAsync(key, [1], default);

        Assert.StartsWith("2026/11/", key);
        Assert.True(File.Exists(Path.Combine(_root, key)));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "2026", "11"), "*.tmp"));
    }

    [Theory]
    [InlineData("../geheim")]
    [InlineData("2026/11/../../../x")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("2026/11/nicht-hex")]
    [InlineData("2026/11/0123456789abcdef0123456789abcdef.exe")]
    [InlineData("")]
    public async Task Keys_that_could_leave_the_media_folder_are_rejected(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.SaveAsync(key, [1], default));
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.OpenReadAsync(key, default));
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.DeleteAsync(key, default));
    }

    [Fact]
    public async Task A_missing_file_gives_null_not_an_exception()
    {
        Assert.Null(await _storage.OpenReadAsync("2026/11/0123456789abcdef0123456789abcdef", default));
    }
}

/// <summary>Anhänge über die HTTP-API (ADR-007, Schritt 3).</summary>
public sealed class AttachmentApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _factory.Dispose();

    private sealed record Person(HttpClient Client, Guid UserId);

    private sealed record ConversationIdBody(Guid ConversationId);

    private sealed record Setup(Guid Group, Guid Chat, Person A, Person B, Person C);

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<Person> SignedInAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsync("/api/auth/register", TestClient.RegisterPayload(TestClient.UniqueEmail()));
        var auth = await response.ReadAsync<AuthBody>();
        client.Authorize(auth.AccessToken);
        return new Person(client, auth.User.Id);
    }

    private Task AddMemberAsync(Guid group, Person person, DateTime? joinedAt = null, GroupRole role = GroupRole.Member) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember { GroupId = group, UserId = person.UserId, Role = role, JoinedAt = joinedAt ?? Start });
            await db.SaveChangesAsync();
            return 0;
        });

    private async Task<Setup> GroupAsync()
    {
        var group = await WithDbAsync(async db =>
        {
            var g = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(g);
            await db.SaveChangesAsync();
            return g.Id;
        });
        var a = await SignedInAsync();
        var b = await SignedInAsync();
        var c = await SignedInAsync();
        await AddMemberAsync(group, a, role: GroupRole.Admin);
        await AddMemberAsync(group, b);
        await AddMemberAsync(group, c);
        var chat = (await a.Client.GetFromJsonAsync<ConversationIdBody>($"/api/groups/{group}/conversation"))!.ConversationId;
        return new Setup(group, chat, a, b, c);
    }

    private static MultipartFormDataContent Form(byte[] file, string fileName, Guid? clientId = null, string? caption = null, Guid? replyTo = null, string contentType = "application/octet-stream")
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent((clientId ?? Guid.NewGuid()).ToString()), "clientMessageId");
        if (caption is not null) form.Add(new StringContent(caption), "caption");
        if (replyTo is not null) form.Add(new StringContent(replyTo.ToString()!), "replyToMessageId");
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(content, "file", fileName);
        return form;
    }

    private static Task<HttpResponseMessage> Upload(Person who, Guid chat, byte[] file, string fileName, Guid? clientId = null, string? caption = null, Guid? replyTo = null) =>
        who.Client.PostAsync($"/api/conversations/{chat}/attachments", Form(file, fileName, clientId, caption, replyTo));

    private static async Task<MessageDto> UploadOkAsync(Person who, Guid chat, byte[] file, string fileName, string? caption = null, Guid? replyTo = null)
    {
        var response = await Upload(who, chat, file, fileName, caption: caption, replyTo: replyTo);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MessageDto>())!;
    }

    private static async Task<MessageDto> SendTextAsync(Person who, Guid chat, string text) =>
        (await (await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text)))
            .Content.ReadFromJsonAsync<MessageDto>())!;

    private static Task<HttpResponseMessage> Download(Person who, Guid chat, long seq, bool thumbnail = false) =>
        who.Client.GetAsync($"/api/conversations/{chat}/messages/{seq}/attachment" + (thumbnail ? "?thumbnail=true" : ""));

    private static async Task<MessageDto> FindAsync(Person viewer, Guid chat, long seq) =>
        (await viewer.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{chat}/messages"))!.Messages.Single(m => m.Seq == seq);

    private int StoredFiles() =>
        Directory.Exists(_factory.MediaPath) ? Directory.GetFiles(_factory.MediaPath, "*", SearchOption.AllDirectories).Length : 0;

    // --- Hochladen ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_image_becomes_a_message_with_size_thumbnail_and_the_caption()
    {
        var t = await GroupAsync();

        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Png(300, 200), "Ausblick.png", caption: "  Schau mal  ");

        Assert.Equal("Schau mal", sent.Body);
        var attachment = sent.Attachment!;
        Assert.Equal(("Ausblick.png", "image/png", "Image", 300, 200, true), (attachment.FileName, attachment.ContentType, attachment.Kind, attachment.Width, attachment.Height, attachment.HasThumbnail));
        Assert.True(attachment.SizeBytes > 0);
        // Alle Mitglieder sehen den Anhang im Verlauf.
        var seen = (await FindAsync(t.C, t.Chat, sent.Seq)).Attachment!;
        Assert.Equal("Ausblick.png", seen.FileName);
        Assert.Equal(2, StoredFiles());
    }

    [Fact]
    public async Task A_document_becomes_a_file_message_without_a_thumbnail()
    {
        var t = await GroupAsync();

        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "Plan.pdf");

        Assert.Equal(("File", false, null), (sent.Attachment!.Kind, sent.Attachment.HasThumbnail, sent.Attachment.Width));
        Assert.Equal(string.Empty, sent.Body);
        Assert.Equal(1, StoredFiles());
    }

    [Fact]
    public async Task A_reply_can_carry_a_file()
    {
        var t = await GroupAsync();
        var question = await SendTextAsync(t.A, t.Chat, "Hast du den Plan?");

        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "Plan.pdf", replyTo: question.Id);

        Assert.Equal(question.Id, sent.ReplyTo!.MessageId);
    }

    [Fact]
    public async Task Quoting_a_message_that_only_has_a_file_names_the_file_instead_of_an_empty_text()
    {
        var t = await GroupAsync();
        var photo = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "strand.png");
        var document = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "Plan.pdf");

        var answerToPhoto = await SendReplyAsync(t.C, t.Chat, "Schön!", photo.Id);
        var answerToDocument = await SendReplyAsync(t.C, t.Chat, "Danke", document.Id);

        Assert.Equal("Foto", answerToPhoto.ReplyTo!.Text);
        Assert.Equal("Plan.pdf", answerToDocument.ReplyTo!.Text);
    }

    [Fact]
    public async Task The_quote_of_a_photo_follows_the_language_of_the_reader()
    {
        var t = await GroupAsync();
        var photo = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "strand.png");
        t.C.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");

        var answer = await SendReplyAsync(t.C, t.Chat, "Nice!", photo.Id);

        Assert.Equal("Photo", answer.ReplyTo!.Text);
    }

    [Fact]
    public async Task A_caption_wins_over_the_file_name_in_a_quote()
    {
        var t = await GroupAsync();
        var photo = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "strand.png", caption: "Urlaub 2026");

        var answer = await SendReplyAsync(t.C, t.Chat, "Wow", photo.Id);

        Assert.Equal("Urlaub 2026", answer.ReplyTo!.Text);
    }

    private static async Task<MessageDto> SendReplyAsync(Person who, Guid chat, string text, Guid replyTo) =>
        (await (await who.Client.PostAsJsonAsync($"/api/conversations/{chat}/messages", new SendMessageRequest(Guid.NewGuid(), text, replyTo)))
            .Content.ReadFromJsonAsync<MessageDto>())!;

    [Fact]
    public async Task Uploading_requires_authentication_and_membership()
    {
        var t = await GroupAsync();
        var outsider = await SignedInAsync();

        var anonymous = await _factory.CreateClient().PostAsync($"/api/conversations/{t.Chat}/attachments", Form(Samples.Pdf(), "x.pdf"));

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Upload(outsider, t.Chat, Samples.Pdf(), "x.pdf")).StatusCode);
        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task A_former_member_cannot_upload()
    {
        var t = await GroupAsync();
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await Upload(t.C, t.Chat, Samples.Pdf(), "x.pdf")).StatusCode);
    }

    [Fact]
    public async Task A_read_only_private_chat_refuses_files()
    {
        var t = await GroupAsync();
        var direct = await t.B.Client.PostAsJsonAsync("/api/conversations/direct", new StartDirectRequest(t.C.UserId));
        var chat = (await direct.Content.ReadFromJsonAsync<ConversationIdBody>())!.ConversationId;
        await t.C.Client.PutAsync($"/api/blocks/{t.B.UserId}", null);

        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(t.B, chat, Samples.Pdf(), "x.pdf")).StatusCode);
        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task A_program_with_a_picture_extension_is_refused_and_nothing_is_stored()
    {
        var t = await GroupAsync();

        var response = await Upload(t.B, t.Chat, Samples.Exe(), "urlaub.jpg");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("nicht erlaubt", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, StoredFiles());
        Assert.Empty((await t.A.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{t.Chat}/messages"))!.Messages);
    }

    [Fact]
    public async Task A_file_over_ten_megabytes_is_refused_with_the_limit_named()
    {
        var t = await GroupAsync();
        var big = new byte[(10 * 1024 * 1024) + 1];
        Array.Copy(Samples.Pdf(), big, Samples.Pdf().Length);

        var response = await Upload(t.B, t.Chat, big, "gross.pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("10 MB", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task A_missing_file_or_id_is_a_clear_validation_error()
    {
        var t = await GroupAsync();
        var noFile = new MultipartFormDataContent { { new StringContent(Guid.NewGuid().ToString()), "clientMessageId" } };
        var noId = new MultipartFormDataContent();
        noId.Add(new ByteArrayContent(Samples.Pdf()), "file", "x.pdf");

        Assert.Equal(HttpStatusCode.BadRequest, (await t.B.Client.PostAsync($"/api/conversations/{t.Chat}/attachments", noFile)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await t.B.Client.PostAsync($"/api/conversations/{t.Chat}/attachments", noId)).StatusCode);
    }

    [Fact]
    public async Task A_caption_over_the_limit_is_refused()
    {
        var t = await GroupAsync();

        var response = await Upload(t.B, t.Chat, Samples.Pdf(), "x.pdf", caption: new string('a', Message.BodyMaxLength + 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task Repeating_the_upload_with_the_same_id_stores_nothing_twice()
    {
        var t = await GroupAsync();
        var id = Guid.NewGuid();

        var first = await Upload(t.B, t.Chat, Samples.Png(), "a.png", id);
        var again = await Upload(t.B, t.Chat, Samples.Png(), "a.png", id);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(2, StoredFiles());
        Assert.Equal(1, await WithDbAsync(db => db.MessageAttachments.CountAsync()));
        Assert.Single((await t.A.Client.GetFromJsonAsync<MessagePageDto>($"/api/conversations/{t.Chat}/messages"))!.Messages);
    }

    [Fact]
    public async Task The_server_never_stores_the_name_or_type_the_sender_claims()
    {
        var t = await GroupAsync();

        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "../../Windows/system32/boese.exe");

        Assert.Equal("boese.pdf", sent.Attachment!.FileName);
        var stored = await WithDbAsync(db => db.MessageAttachments.SingleAsync());
        Assert.Matches("^\\d{4}/\\d{2}/[0-9a-f]{32}$", stored.StorageKey);
    }

    // --- Herunterladen -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Members_download_the_image_and_its_thumbnail()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Png(900, 600), "Bild.png");

        var original = await Download(t.C, t.Chat, sent.Seq);
        var thumb = await Download(t.C, t.Chat, sent.Seq, thumbnail: true);

        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        Assert.Equal("image/png", original.Content.Headers.ContentType!.MediaType);
        using var full = SKBitmap.Decode(await original.Content.ReadAsByteArrayAsync());
        Assert.Equal((900, 600), (full.Width, full.Height));
        Assert.Equal("image/webp", thumb.Content.Headers.ContentType!.MediaType);
        using var small = SKBitmap.Decode(await thumb.Content.ReadAsByteArrayAsync());
        Assert.Equal(480, small.Width);
    }

    [Fact]
    public async Task Downloads_are_hardened_against_being_treated_as_a_web_page()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Text("<html><script>alert(1)</script></html>"), "seite.txt");

        var response = await Download(t.C, t.Chat, sent.Seq);

        Assert.StartsWith("text/plain", response.Content.Headers.ContentType!.ToString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("sandbox", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("private", response.Headers.CacheControl!.ToString());
        // Dokumente werden heruntergeladen statt im Browser geöffnet.
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("seite.txt", response.Content.Headers.ContentDisposition.FileName?.Trim('"'));
    }

    [Fact]
    public async Task Images_are_shown_inline_with_the_same_protections()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Jpeg(), "bild.jpg");

        var response = await Download(t.C, t.Chat, sent.Seq);

        Assert.Equal("inline", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Outsiders_former_members_and_the_unauthenticated_get_nothing()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "geheim.png");
        var outsider = await SignedInAsync();
        await t.C.Client.PostAsync($"/api/groups/{t.Group}/leave", null);

        Assert.Equal(HttpStatusCode.NotFound, (await Download(outsider, t.Chat, sent.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Download(t.C, t.Chat, sent.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync($"/api/conversations/{t.Chat}/messages/{sent.Seq}/attachment")).StatusCode);
    }

    [Fact]
    public async Task Someone_who_joined_later_cannot_fetch_files_from_before_they_joined()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "alt.png");
        await Task.Delay(60);
        var late = await SignedInAsync();
        await AddMemberAsync(t.Group, late, DateTime.UtcNow);

        Assert.Equal(HttpStatusCode.NotFound, (await Download(late, t.Chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task A_message_without_a_file_or_an_unknown_one_gives_404()
    {
        var t = await GroupAsync();
        var plain = await SendTextAsync(t.B, t.Chat, "Nur Text");

        Assert.Equal(HttpStatusCode.NotFound, (await Download(t.A, t.Chat, plain.Seq)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Download(t.A, t.Chat, 999)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Download(t.A, t.Chat, plain.Seq, thumbnail: true)).StatusCode);
    }

    [Fact]
    public async Task A_file_has_no_thumbnail_to_fetch()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "x.pdf");

        Assert.Equal(HttpStatusCode.NotFound, (await Download(t.A, t.Chat, sent.Seq, thumbnail: true)).StatusCode);
    }

    // --- Löschen, Bearbeiten, Melden ---------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_the_message_removes_the_files_and_the_row()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "weg.png");
        Assert.Equal(2, StoredFiles());

        var delete = await t.B.Client.DeleteAsync($"/api/conversations/{t.Chat}/messages/{sent.Seq}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(0, StoredFiles());
        Assert.Equal(0, await WithDbAsync(db => db.MessageAttachments.CountAsync()));
        Assert.Null((await FindAsync(t.C, t.Chat, sent.Seq)).Attachment);
        Assert.Equal(HttpStatusCode.NotFound, (await Download(t.C, t.Chat, sent.Seq)).StatusCode);
    }

    [Fact]
    public async Task A_moderator_deleting_the_message_removes_the_file_too()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "boese.pdf");

        await t.A.Client.DeleteAsync($"/api/conversations/{t.Chat}/messages/{sent.Seq}");

        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task The_caption_of_a_file_message_can_be_edited_and_the_file_stays()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Png(), "x.png", caption: "Alt");

        var edit = await t.B.Client.PutAsJsonAsync($"/api/conversations/{t.Chat}/messages/{sent.Seq}", new EditMessageRequest("Neu"));

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var seen = await FindAsync(t.C, t.Chat, sent.Seq);
        Assert.Equal(("Neu", "x.png"), (seen.Body, seen.Attachment!.FileName));
        Assert.Equal(2, StoredFiles());
    }

    [Fact]
    public async Task Reporting_a_file_message_names_the_file_in_the_copy()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.Pdf(), "Rechnung.pdf", caption: "Bitte zahlen");

        var report = await t.C.Client.PostAsJsonAsync(
            $"/api/conversations/{t.Chat}/messages/{sent.Seq}/report", new Messenger.Application.Safety.Dtos.ReportMemberRequest("Spam", null));
        var reports = (await t.A.Client.GetFromJsonAsync<List<ReportDto>>($"/api/groups/{t.Group}/reports"))!;

        Assert.Equal(HttpStatusCode.NoContent, report.StatusCode);
        Assert.Equal("Bitte zahlen\n[Anhang: Rechnung.pdf]", Assert.Single(reports).MessageText);
    }

    [Fact]
    public async Task The_chat_list_shows_what_kind_of_file_the_last_message_is()
    {
        var t = await GroupAsync();
        await UploadOkAsync(t.B, t.Chat, Samples.Png(), "foto.png");

        var list = (await t.C.Client.GetFromJsonAsync<ConversationListDto>("/api/conversations"))!;

        Assert.Equal("Image", list.Conversations.Single().LastMessage!.AttachmentKind);
    }

    [Fact]
    public async Task Photos_are_stored_without_their_location()
    {
        var t = await GroupAsync();
        var sent = await UploadOkAsync(t.B, t.Chat, Samples.WithExif(Samples.Jpeg(), orientation: 1), "urlaub.jpg");

        var bytes = await (await Download(t.C, t.Chat, sent.Seq)).Content.ReadAsByteArrayAsync();

        Assert.DoesNotContain("GPS-Kennung", Encoding.ASCII.GetString(bytes));
    }

    [Fact]
    public async Task Uploads_count_against_the_message_rate_limit()
    {
        // Das Limit liegt in der Testumgebung bei 30 pro Minute. Der 31. Upload wird gebremst.
        var t = await GroupAsync();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 32; i++) statuses.Add((await Upload(t.B, t.Chat, Samples.Pdf(), "x.pdf")).StatusCode);

        Assert.Equal(30, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }
}
