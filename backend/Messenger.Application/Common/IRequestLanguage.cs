namespace Messenger.Application.Common;

/// <summary>
/// Die Sprache der aktuellen Anfrage: „de“ oder „en“. Sie kommt vom Client (Header <c>Accept-Language</c>). Ohne Anfrage,
/// etwa in Hintergrundjobs, ist es Deutsch.
/// </summary>
public interface IRequestLanguage
{
    string Code { get; }
}

/// <summary>Immer Deutsch. Vorgabe, wenn keine Anfrage läuft.</summary>
public sealed class DefaultRequestLanguage : IRequestLanguage
{
    public string Code => "de";
}
