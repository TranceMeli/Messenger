using FluentValidation;
using Messenger.Application.Common;

namespace Messenger.Application.Search;

/// <summary>Ein Stück des Auszugs. <c>Match</c> markiert, was zum Suchbegriff passt (die Oberfläche hebt es hervor).</summary>
public sealed record SnippetPart(string Text, bool Match);

/// <summary>Eine Unterhaltung, deren Name zur Suche passt.</summary>
public sealed record ChatHitDto(
    Guid ConversationId, string Type, string Title, string? Topic, Guid? GroupId, bool IsArchived);

/// <param name="Snippet">Auszug um den Treffer, in Stücken mit Markierung.</param>
/// <param name="AttachmentFileName">Gesetzt, wenn die Nachricht eine Datei hat (der Name zählt zur Suche).</param>
public sealed record MessageHitDto(
    Guid ConversationId,
    string ConversationType,
    string ConversationTitle,
    long Seq,
    Guid MessageId,
    Guid SenderId,
    string SenderName,
    bool IsMine,
    DateTime CreatedAt,
    IReadOnlyList<SnippetPart> Snippet,
    string? AttachmentFileName,
    bool IsArchived);

/// <param name="HasMore">Es gibt weitere Nachrichten-Treffer, als hier stehen. Ein genauerer Suchbegriff hilft.</param>
public sealed record SearchResultDto(
    string Query, IReadOnlyList<ChatHitDto> Chats, IReadOnlyList<MessageHitDto> Messages, bool HasMore);

public interface ISearchService
{
    /// <summary>
    /// Sucht in den Chats des Nutzers: im Namen von Gruppen und Personen und im Text und Dateinamen von Nachrichten.
    /// Es gibt nur Treffer aus Unterhaltungen, die der Nutzer noch sieht, und nur aus Nachrichten ab seinem Beitritt.
    /// Gelöschte Nachrichten und Nachrichten blockierter Personen erscheinen nie. Archivierte Chats werden mitdurchsucht.
    /// </summary>
    /// <param name="type">„all“, „groups“ oder „direct“.</param>
    Task<Result<SearchResultDto>> SearchAsync(Guid userId, string query, string type, int limit, CancellationToken ct);
}

/// <summary>Regeln für den Suchbegriff, an einer Stelle für Dienst und Tests.</summary>
public static class SearchRules
{
    public const int MinTermLength = 2;
    public const int MaxQueryLength = 100;
    public const int MaxTerms = 8;
    public const int DefaultLimit = 30;
    public const int MaxLimit = 50;

    public static readonly IReadOnlyList<string> Types = ["all", "groups", "direct"];

    /// <summary>
    /// Zerlegt den Begriff in Wörter aus Buchstaben und Ziffern. Alles andere (Anführungszeichen, Klammern, Sternchen,
    /// AND, OR, NEAR, Minus) ist für Nutzer Text und nie ein Befehl für die Volltextsuche: Wörter, die kürzer als zwei
    /// Zeichen sind, fallen weg, es zählen höchstens acht.
    /// </summary>
    public static IReadOnlyList<string> Terms(string? query) =>
        System.Text.RegularExpressions.Regex.Matches(query ?? string.Empty, @"[\p{L}\p{N}]+")
            .Select(m => m.Value)
            .Where(t => t.Length >= MinTermLength)
            .Take(MaxTerms)
            .ToList();
}

public sealed class SearchQueryValidator : AbstractValidator<SearchQuery>
{
    public SearchQueryValidator()
    {
        RuleFor(x => x.Q)
            .Must(q => q is not null && q.Trim().Length <= SearchRules.MaxQueryLength)
            .WithMessage($"Der Suchbegriff darf höchstens {SearchRules.MaxQueryLength} Zeichen lang sein.")
            .Must(q => SearchRules.Terms(q).Count > 0)
            .WithMessage($"Bitte gib mindestens {SearchRules.MinTermLength} Buchstaben oder Ziffern ein.");
        RuleFor(x => x.Type).Must(t => SearchRules.Types.Contains(t)).WithMessage("Unbekannter Filter.");
        RuleFor(x => x.Limit).InclusiveBetween(1, SearchRules.MaxLimit).WithMessage($"Das Limit liegt zwischen 1 und {SearchRules.MaxLimit}.");
    }
}

public sealed record SearchQuery(string? Q, string Type = "all", int Limit = SearchRules.DefaultLimit);
