using Messenger.Application.Mail;
using Messenger.Domain.Users;
using Messenger.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Messenger.Infrastructure.Mail;

/// <summary>
/// Das lokale „Postfach“ (ADR-010): Statt eine Mail zu versenden, speichert diese Fassung sie in der Datenbank. In der
/// Entwicklung lässt sie sich unter /dev/mailbox lesen. Das Protokoll nennt nur Empfänger und Art, nie den Inhalt,
/// denn der enthält Links, mit denen sich ein Konto übernehmen ließe.
/// </summary>
public sealed class LocalEmailSender(AppDbContext db, TimeProvider time, ILogger<LocalEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        db.LocalMails.Add(new LocalMail
        {
            To = message.To,
            Subject = Truncate(message.Subject, LocalMail.SubjectMaxLength),
            Body = Truncate(message.Body, LocalMail.BodyMaxLength),
            Kind = message.Kind,
            CreatedAt = time.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Mail {Kind} an {To} im lokalen Postfach abgelegt.", message.Kind, message.To);
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];
}
