using Messenger.Application.Mail;

namespace Messenger.Infrastructure.Mail;

/// <summary>Die Texte der Konto-Mails auf Deutsch und English. Die Sprache kommt aus der Anfrage (<c>Accept-Language</c>).</summary>
public static class AccountMails
{
    public const string ConfirmEmail = "ConfirmEmail";
    public const string ResetPassword = "ResetPassword";

    public static EmailMessage Confirmation(string to, string name, string link, int hours, string language) =>
        language == "en"
            ? new EmailMessage(to, "Confirm your email address for WeeOo",
                $"Hello {name},\n\nplease confirm your email address to finish signing up for WeeOo:\n\n{link}\n\nThe link is valid for {hours} hours and works once. If you did not sign up, you can ignore this mail.",
                ConfirmEmail)
            : new EmailMessage(to, "Bestätige deine E-Mail-Adresse für WeeOo",
                $"Hallo {name},\n\nbitte bestätige deine E-Mail-Adresse, damit deine Anmeldung bei WeeOo abgeschlossen ist:\n\n{link}\n\nDer Link gilt {hours} Stunden und nur einmal. Wenn du dich nicht angemeldet hast, kannst du diese Mail ignorieren.",
                ConfirmEmail);

    public static EmailMessage PasswordReset(string to, string name, string link, int minutes, string language) =>
        language == "en"
            ? new EmailMessage(to, "Reset your WeeOo password",
                $"Hello {name},\n\nsomeone asked to reset the password of your WeeOo account. If that was you, choose a new password here:\n\n{link}\n\nThe link is valid for {minutes} minutes and works once. If you did not ask for this, you can ignore this mail. Your password stays unchanged.",
                ResetPassword)
            : new EmailMessage(to, "Setze dein WeeOo-Passwort zurück",
                $"Hallo {name},\n\njemand hat darum gebeten, das Passwort deines WeeOo-Kontos zurückzusetzen. Wenn du das warst, wähle hier ein neues Passwort:\n\n{link}\n\nDer Link gilt {minutes} Minuten und nur einmal. Wenn du das nicht angefordert hast, kannst du diese Mail ignorieren. Dein Passwort bleibt unverändert.",
                ResetPassword);
}
