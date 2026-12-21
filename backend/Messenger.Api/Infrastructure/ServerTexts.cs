using System.Text.RegularExpressions;

namespace Messenger.Api.Infrastructure;

/// <summary>
/// Die englischen Fassungen der Meldungen, die der Server an Clients schickt. Der Quelltext bleibt Deutsch (eine Quelle
/// der Wahrheit pro Meldung). Die Antwort wird erst am Rand übersetzt: Der Client schickt seine Sprache im Header
/// <c>Accept-Language</c>. Texte ohne Eintrag erscheinen unverändert auf Deutsch. Ein Test prüft, dass jede Meldung im
/// Quelltext einen Eintrag hat.
/// </summary>
public static class ServerTexts
{
    public const string German = "de";
    public const string English = "en";

    /// <summary>Wählt aus <c>Accept-Language</c> die Sprache: „en“ für alle englischen Varianten, sonst Deutsch.</summary>
    public static string LanguageOf(string? acceptLanguage)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage))
        {
            return German;
        }

        foreach (var part in acceptLanguage.Split(','))
        {
            var tag = part.Split(';')[0].Trim().ToLowerInvariant();
            if (tag.StartsWith("de", StringComparison.Ordinal))
            {
                return German;
            }

            if (tag.StartsWith("en", StringComparison.Ordinal))
            {
                return English;
            }
        }

        return German;
    }

    /// <summary>Übersetzt einen Text in die Sprache. Unbekannte Texte und Deutsch bleiben unverändert.</summary>
    public static string Translate(string text, string language)
    {
        if (language != English || string.IsNullOrEmpty(text))
        {
            return text;
        }

        if (Exact.TryGetValue(text, out var english))
        {
            return english;
        }

        foreach (var (pattern, template) in Patterns)
        {
            var match = pattern.Match(text);
            if (!match.Success)
            {
                continue;
            }

            var result = template;
            foreach (Group group in match.Groups)
            {
                if (!string.IsNullOrEmpty(group.Name) && !char.IsDigit(group.Name[0]))
                {
                    result = result.Replace("{" + group.Name + "}", group.Value);
                }
            }

            return result;
        }

        return text;
    }

    /// <summary>Übersetzt jede Meldung einer Feldliste.</summary>
    public static string[] Translate(IEnumerable<string> texts, string language) =>
        texts.Select(t => Translate(t, language)).ToArray();

    /// <summary>Ob für den deutschen Text eine englische Fassung vorliegt (für den Vollständigkeitstest).</summary>
    public static bool HasTranslation(string germanText) =>
        Exact.ContainsKey(germanText) || Patterns.Any(p => p.Pattern.IsMatch(germanText));

    private static (Regex Pattern, string English) Template(string german, string english)
    {
        // „{n}“ im deutschen Text steht für eine Zahl oder ein Wort und wird in die englische Vorlage übernommen.
        var escaped = Regex.Escape(german);
        var pattern = Regex.Replace(escaped, @"\\\{(\w+)\}", "(?<$1>.+?)");
        return (new Regex("^" + pattern + "$", RegexOptions.CultureInvariant), english);
    }

    private static readonly (Regex Pattern, string English)[] PatternList =
    [
        Template("Bitte wähle mindestens {n} Interessen.", "Please choose at least {n} interests."),
        Template("Du kannst höchstens {n} Interessen wählen.", "You can choose at most {n} interests."),
        Template("Bitte wähle zuerst mindestens {n} Interessen.", "Please choose at least {n} interests first."),
        Template("Die Nachricht darf höchstens {n} Zeichen lang sein.", "The message can be at most {n} characters long."),
        Template("Der Text darf höchstens {n} Zeichen lang sein.", "The text can be at most {n} characters long."),
        Template("Der Suchbegriff darf höchstens {n} Zeichen lang sein.", "The search term can be at most {n} characters long."),
        Template("Bitte gib mindestens {n} Buchstaben oder Ziffern ein.", "Please enter at least {n} letters or digits."),
        Template("Das Limit liegt zwischen 1 und {n}.", "The limit is between 1 and {n}."),
        Template("Der Name braucht mindestens {n} Zeichen.", "The name needs at least {n} characters."),
        Template("Der Name darf höchstens {n} Zeichen lang sein.", "The name can be at most {n} characters long."),
        Template(
            "Du hast schon {n} Vorschläge, die noch geprüft werden. Warte, bis einer freigegeben ist.",
            "You already have {n} suggestions under review. Wait until one is approved."),
        Template(
            "Du kannst höchstens {n} Chats anheften. Löse zuerst einen anderen.",
            "You can pin at most {n} chats. Unpin another one first."),
        Template(
            "Du kannst eine Nachricht nur {n} Minuten lang bearbeiten.",
            "You can only edit a message for {n} minutes."),
        Template("Die Datei ist zu groß. Erlaubt sind bis zu {n}.", "The file is too large. Files up to {n} are allowed."),
    ];

    private static IEnumerable<(Regex Pattern, string English)> Patterns => PatternList;

    private static readonly Dictionary<string, string> Exact = new()
    {
        // Allgemein
        ["Keine Sitzung vorhanden."] = "No session.",
        ["CSRF-Header fehlt."] = "CSRF header missing.",
        ["Unzulässige Origin."] = "Origin not allowed.",
        ["Es ist ein unerwarteter Fehler aufgetreten."] = "An unexpected error occurred.",
        ["Bitte prüfe deine Eingaben."] = "Please check your input.",
        ["Bitte prüfe deine Auswahl."] = "Please check your selection.",
        ["Nicht gefunden."] = "Not found.",
        ["Nicht angemeldet."] = "Not signed in.",

        // Anmeldung und Konto
        ["E-Mail oder Passwort ist falsch."] = "Email or password is incorrect.",
        ["Die Sitzung ist ungültig oder abgelaufen. Bitte melde dich neu an."] = "The session is invalid or has expired. Please log in again.",
        ["Diese E-Mail-Adresse ist bereits registriert."] = "This email address is already registered.",
        ["Der Link ist ungültig oder abgelaufen. Fordere bitte einen neuen an."] = "The link is invalid or has expired. Please request a new one.",
        ["Bitte bestätige zuerst deine E-Mail-Adresse. Den Link findest du in deinem Postfach."] = "Please confirm your email address first. You will find the link in your mailbox.",
        ["Die Registrierung ist nicht möglich."] = "Registration is not possible.",
        ["Zu viele Fehlversuche. Das Konto ist vorübergehend gesperrt. Bitte versuche es später erneut."] = "Too many failed attempts. The account is temporarily locked. Please try again later.",
        ["Das Passwort braucht mindestens einen Kleinbuchstaben."] = "The password needs at least one lowercase letter.",
        ["Das Passwort braucht mindestens einen Großbuchstaben."] = "The password needs at least one uppercase letter.",
        ["Das Passwort braucht mindestens eine Ziffer."] = "The password needs at least one digit.",
        ["Gerät nicht gefunden."] = "Device not found.",
        ["Profil nicht gefunden."] = "Profile not found.",
        ["Die Sprache muss ein Code wie „de“ oder „en-GB“ sein."] = "The language must be a code like “de” or “en-GB”.",
        ["Die Zeitzone ist unbekannt."] = "The time zone is unknown.",

        // Katalog und Matching
        ["Bitte wähle eine Kategorie."] = "Please choose a category.",
        ["Bitte gib einen Namen ein."] = "Please enter a name.",
        ["Diese Kategorie gibt es nicht."] = "This category does not exist.",
        ["Dieses Interesse ist nicht verfügbar."] = "This interest is not available.",
        ["Der Name braucht mindestens einen Buchstaben."] = "The name needs at least one letter.",
        ["Dieser Name ist nicht möglich. Bitte wähle eine andere Bezeichnung."] = "This name is not possible. Please choose a different one.",
        ["Zu viele Ziele gewählt."] = "Too many goals chosen.",
        ["Ungültiges Ziel."] = "Invalid goal.",
        ["Ungültiges Interesse."] = "Invalid interest.",
        ["Ungültige Aktivitätszeit."] = "Invalid activity time.",
        ["Mindestens ein Interesse ist unbekannt oder nicht verfügbar."] = "At least one interest is unknown or not available.",
        ["Mindestens ein Ziel ist unbekannt."] = "At least one goal is unknown.",

        // Gruppen und Moderation
        ["Die Rolle muss „Member“ oder „Moderator“ sein."] = "The role must be “Member” or “Moderator”.",
        ["Gruppe nicht gefunden."] = "Group not found.",
        ["Dafür fehlt dir die Berechtigung in dieser Gruppe."] = "You do not have permission for this in this group.",
        ["Mitglied nicht gefunden."] = "Member not found.",
        ["Gegen dieses Mitglied darfst du das nicht tun."] = "You may not do this to this member.",
        ["Diese Rolle kann nicht vergeben werden."] = "This role cannot be assigned.",
        ["Bitte wähle einen Grund aus."] = "Please choose a reason.",
        ["Bitte wähle eine Entscheidung aus."] = "Please choose a decision.",
        ["Diese Meldung ist bereits entschieden."] = "This report has already been decided.",
        ["Bei dieser Meldung darfst du nicht entscheiden."] = "You may not decide on this report.",
        ["Die Person ist nicht mehr in der Gruppe. Du kannst die Meldung abweisen."] = "The person is no longer in the group. You can dismiss the report.",
        ["Du kannst dich nicht selbst blockieren."] = "You cannot block yourself.",
        ["Du kannst dich nicht selbst melden."] = "You cannot report yourself.",
        ["Du kannst deine eigene Nachricht nicht melden."] = "You cannot report your own message.",
        ["Diese Nachricht wurde gelöscht und lässt sich nicht mehr melden."] = "This message was deleted and can no longer be reported.",
        ["Für diese Nachricht ist keine Moderation zuständig, weil ihr keine Gruppe mehr teilt. Du kannst die Person blockieren."] = "No moderation is responsible for this message because you no longer share a group. You can block the person.",
        ["Du hast diese Person bereits gemeldet. Die Meldung wird geprüft."] = "You have already reported this person. The report is being reviewed.",
        ["Diese Person wurde nicht gefunden."] = "This person was not found.",

        // Chat und Nachrichten
        ["Unterhaltung nicht gefunden."] = "Conversation not found.",
        ["In dieser Unterhaltung kannst du nicht mehr schreiben."] = "You can no longer write in this conversation.",
        ["Du kannst dir nicht selbst schreiben."] = "You cannot write to yourself.",
        ["Nachricht nicht gefunden."] = "Message not found.",
        ["Die Nummer darf nicht negativ sein."] = "The number cannot be negative.",
        ["Diese Nachrichten-ID wurde schon für eine andere Unterhaltung verwendet."] = "This message ID has already been used for another conversation.",
        ["Die Nachricht konnte gerade nicht gespeichert werden. Bitte versuche es erneut."] = "The message could not be saved right now. Please try again.",
        ["Die Nachricht, auf die du antwortest, gibt es nicht."] = "The message you are replying to does not exist.",
        ["Auf eine gelöschte Nachricht lässt sich nicht antworten."] = "You cannot reply to a deleted message.",
        ["Auf eine gelöschte Nachricht lässt sich nicht reagieren."] = "You cannot react to a deleted message.",
        ["Eine gelöschte Nachricht lässt sich nicht bearbeiten."] = "A deleted message cannot be edited.",
        ["Du kannst nur deine eigenen Nachrichten bearbeiten."] = "You can only edit your own messages.",
        ["Du darfst diese Nachricht nicht löschen."] = "You may not delete this message.",
        ["Diese Reaktion gibt es nicht."] = "This reaction does not exist.",
        ["Bitte schreibe eine Nachricht."] = "Please write a message.",
        ["Die Nachricht braucht eine ID."] = "The message needs an ID.",
        ["Bitte wähle eine Datei."] = "Please choose a file.",
        ["„before“ und „afterSeq“ lassen sich nicht kombinieren."] = "“before” and “afterSeq” cannot be combined.",
        ["Unbekannter Filter."] = "Unknown filter.",

        // Dateien
        ["Die Datei ist leer."] = "The file is empty.",
        ["Dieser Dateityp ist nicht erlaubt. Erlaubt sind Bilder, PDF, Text, CSV und Office-Dokumente."] = "This file type is not allowed. Allowed are images, PDF, text, CSV and Office documents.",
        ["Dieses Bild lässt sich nicht lesen."] = "This image cannot be read.",
        ["Das Bild hat zu viele Bildpunkte. Bitte verkleinere es."] = "The image has too many pixels. Please make it smaller.",
        ["Dieses Bild lässt sich nicht verarbeiten."] = "This image cannot be processed.",

        // Mitteilungen
        ["Mitteilungen sind auf diesem Server nicht eingerichtet."] = "Notifications are not set up on this server.",
        ["Diese Adresse ist kein bekannter Push-Dienst."] = "This address is not a known push service.",
        ["Die Schlüssel des Abonnements sind ungültig."] = "The subscription keys are invalid.",
        ["Auf diesem Gerät sind Mitteilungen nicht eingeschaltet."] = "Notifications are not turned on for this device.",
        ["Das Abonnement ist abgelaufen. Schalte Mitteilungen bitte neu ein."] = "The subscription has expired. Please turn notifications on again.",
        ["Der Push-Dienst hat die Testmitteilung nicht angenommen. Versuche es gleich noch einmal."] = "The push service did not accept the test notification. Please try again in a moment.",
    };
}
