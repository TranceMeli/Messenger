namespace Messenger.Application.Mail;

/// <param name="Kind">Art der Mail („ConfirmEmail“, „ResetPassword“), damit Tests und das lokale Postfach sie unterscheiden können.</param>
public sealed record EmailMessage(string To, string Subject, string Body, string Kind);

/// <summary>
/// Verschickt E-Mails. Lokal gibt es keinen Mailserver: Die Standardfassung legt jede Mail in ein lokales Postfach
/// (ADR-010). Ein echter SMTP-Dienst ersetzt sie später, ohne dass sich Aufrufer ändern.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}
