using Messenger.Application.Common;
using Messenger.Application.Safety.Dtos;
using Messenger.Domain.Safety;

namespace Messenger.Application.Safety;

/// <summary>Blockieren und Melden. Beides geht nur gegen Menschen, die man aus einer gemeinsamen Gruppe kennt.</summary>
public interface IUserSafetyService
{
    Task<IReadOnlyList<BlockedUserDto>> ListBlockedAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Blockiert einen Nutzer. Nur möglich, wenn beide gerade in einer gemeinsamen Gruppe sind. Sonst <c>NotFound</c>,
    /// damit sich über diesen Weg nicht prüfen lässt, welche Nutzer es gibt. Wiederholen ändert nichts.
    /// </summary>
    Task<Result> BlockAsync(Guid userId, Guid targetUserId, CancellationToken ct);

    /// <summary>Hebt eine Blockade auf. Gibt es keine, ist das kein Fehler.</summary>
    Task<Result> UnblockAsync(Guid userId, Guid targetUserId, CancellationToken ct);

    /// <summary>
    /// Meldet ein Mitglied der Gruppe. Pro Person und Gruppe gibt es höchstens eine offene Meldung (<c>Conflict</c>).
    /// </summary>
    Task<Result> ReportAsync(
        Guid userId, Guid groupId, Guid targetUserId, ReportReason reason, string? details, CancellationToken ct);

    /// <summary>
    /// Meldet eine Nachricht. Gruppennachrichten gehen an die Moderation der Gruppe, private Nachrichten an die einer
    /// gemeinsamen Gruppe (die alphabetisch erste). Der Text wird als Kopie mitgespeichert. Es gelten dieselben Regeln wie
    /// beim Melden einer Person (eine offene Meldung pro Fall, Begrenzung pro Nutzer). Nur fremde, sichtbare Nachrichten.
    /// </summary>
    Task<Result> ReportMessageAsync(
        Guid userId, Guid conversationId, long seq, ReportReason reason, string? details, CancellationToken ct);
}
