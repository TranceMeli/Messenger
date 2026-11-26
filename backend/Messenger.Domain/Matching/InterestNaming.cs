using System.Text;

namespace Messenger.Domain.Matching;

/// <summary>
/// Regeln für vorgeschlagene Interessen (ADR-006): Schwellen, Namensprüfung und der Schlüssel, über den gleiche
/// Vorschläge zusammengeführt werden. Rein und ohne Datenbank, damit die Regeln einzeln testbar sind.
/// </summary>
public static class InterestNaming
{
    /// <summary>So viele verschiedene Personen müssen ein Interesse vorschlagen, bis es für alle erscheint.</summary>
    public const int ApprovalThreshold = 3;

    /// <summary>Gegen Spam: so viele ausstehende Vorschläge darf eine Person gleichzeitig haben.</summary>
    public const int MaxPendingPerUser = 5;

    public const int NameMinLength = 2;

    // Grundschutz, kein Ersatz für Moderation. Verglichen wird gegen den Schlüssel, also ohne Groß-/Kleinschreibung und Umlaute.
    // Bewusst nur eindeutige Begriffe: Kurze Bruchstücke wie „arsch“ oder „sex“ würden „Marschmusik“ oder „Essex“ treffen.
    private static readonly string[] BlockedTerms =
    [
        "ficken", "fotze", "nazi", "hitler", "neger", "schlampe", "wichser", "porno", "fuck", "bitch", "cunt",
        "nigger", "vergewalt",
    ];

    /// <summary>Entfernt überflüssige Leerzeichen am Rand und doppelte dazwischen.</summary>
    public static string Normalize(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Der Schlüssel eines Namens: Kleinbuchstaben, Umlaute und ß umgeschrieben, alles außer Buchstaben und Ziffern
    /// wird zu einem einzelnen Bindestrich. „Brett Spiele“ und „brett-spiele“ sind damit dasselbe Interesse.
    /// </summary>
    public static string CreateKey(string name)
    {
        var sb = new StringBuilder();
        var pendingDash = false;
        foreach (var raw in name.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            var replacement = raw switch
            {
                'ä' => "ae",
                'ö' => "oe",
                'ü' => "ue",
                'ß' => "ss",
                _ when char.IsLetterOrDigit(raw) => raw.ToString(),
                _ => null,
            };

            if (replacement is null)
            {
                pendingDash = sb.Length > 0;
                continue;
            }

            if (pendingDash) sb.Append('-');
            pendingDash = false;
            sb.Append(replacement);
        }
        return sb.ToString();
    }

    /// <summary>Gibt eine Fehlermeldung für den Nutzer zurück oder `null`, wenn der Name in Ordnung ist.</summary>
    public static string? Validate(string normalizedName)
    {
        if (normalizedName.Length < NameMinLength)
            return $"Der Name braucht mindestens {NameMinLength} Zeichen.";
        if (normalizedName.Length > Interest.NameMaxLength)
            return $"Der Name darf höchstens {Interest.NameMaxLength} Zeichen lang sein.";
        if (!normalizedName.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '&' or '.' or '+' or '\''))
            return "Erlaubt sind Buchstaben, Ziffern, Leerzeichen und - & . + '.";
        if (!normalizedName.Any(char.IsLetter))
            return "Der Name braucht mindestens einen Buchstaben.";

        var key = CreateKey(normalizedName);
        if (BlockedTerms.Any(term => key.Contains(term, StringComparison.Ordinal)))
            return "Dieser Name ist nicht möglich. Bitte wähle eine andere Bezeichnung.";
        return null;
    }
}
