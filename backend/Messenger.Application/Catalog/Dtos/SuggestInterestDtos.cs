namespace Messenger.Application.Catalog.Dtos;

public sealed record SuggestInterestRequest(int CategoryId, string Name);

/// <summary>Wie ein Vorschlag ausgegangen ist, damit die Oberfläche das Richtige sagen kann.</summary>
public enum SuggestionOutcome
{
    /// <summary>Neu angelegt, wartet auf weitere Vorschläge.</summary>
    Created,

    /// <summary>Gab es als ausstehenden Vorschlag, die Person unterstützt ihn jetzt.</summary>
    Supported,

    /// <summary>Mit diesem Vorschlag wurde die Schwelle erreicht, das Interesse ist für alle freigegeben.</summary>
    Approved,

    /// <summary>Gibt es schon im Katalog. Die Person kann es einfach auswählen.</summary>
    AlreadyExists,

    /// <summary>Die Person hat genau dieses Interesse schon vorgeschlagen.</summary>
    AlreadyPending,
}

public sealed record SuggestInterestResultDto(SuggestionOutcome Outcome, InterestDto Interest);

/// <summary>Ein eigener, noch ausstehender Vorschlag.</summary>
public sealed record SuggestedInterestDto(int Id, int CategoryId, string Name);
