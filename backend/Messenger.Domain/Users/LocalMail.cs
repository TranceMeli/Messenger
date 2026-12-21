namespace Messenger.Domain.Users;

/// <summary>
/// Eine „verschickte“ Mail im lokalen Postfach (ADR-010). Es gibt keinen Mailserver: Jede Mail landet hier und lässt sich
/// in der Entwicklung unter /dev/mailbox lesen. In keiner anderen Umgebung wird das Postfach ausgeliefert.
/// </summary>
public class LocalMail
{
    public const int AddressMaxLength = 254;
    public const int SubjectMaxLength = 200;
    public const int BodyMaxLength = 4000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string To { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    /// <summary>„ConfirmEmail“ oder „ResetPassword“.</summary>
    public string Kind { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
