namespace Messenger.Domain.Matching;

public enum InterestStatus
{
    /// <summary>Für alle wählbar und für das Matching gewichtet.</summary>
    Approved = 0,

    /// <summary>Von einem Nutzer vorgeschlagen. Nur für den Vorschlagenden sichtbar, ohne Matching-Gewicht (ADR-003).</summary>
    Pending = 1,

    Rejected = 2,
}
