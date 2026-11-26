using Messenger.Application.Common;
using Messenger.Domain.Messaging;

namespace Messenger.Application.Messaging;

/// <summary>Was ein Nutzer in einer Unterhaltung darf.</summary>
/// <param name="VisibleFrom">
/// Ab wann der Nutzer den Verlauf sehen darf. Bei Gruppenchats ab dem Beitritt, bei privaten Unterhaltungen
/// <c>null</c> (alles).
/// </param>
/// <param name="CanWrite">Bei Gruppenchats immer. Privat nur, solange beide eine Gruppe teilen und niemand blockiert hat.</param>
public sealed record ConversationAccess(
    Guid ConversationId,
    ConversationType Type,
    Guid? GroupId,
    Guid? OtherUserId,
    DateTime? VisibleFrom,
    bool CanWrite);

/// <summary>
/// Die einzige Stelle, die entscheidet, ob jemand eine Unterhaltung lesen oder in ihr schreiben darf. Jeder Endpunkt
/// und jeder SignalR-Zugriff geht hier durch. Zugriff folgt aus der Gruppenmitgliedschaft oder dem Paar, nie aus
/// einer eigenen Liste, die auseinanderlaufen könnte.
/// </summary>
public interface IConversationAuthorizer
{
    /// <summary>Zugriff des Nutzers, oder <c>null</c>, wenn er die Unterhaltung nicht sehen darf (auch bei unbekannter ID).</summary>
    Task<ConversationAccess?> GetAccessAsync(Guid userId, Guid conversationId, CancellationToken ct);

    /// <summary>
    /// Ob zwei Personen privat miteinander schreiben dürfen: Sie teilen gerade eine aktive Gruppe, und keiner hat den
    /// anderen blockiert. Dieselbe Regel entscheidet über das Anlegen und über das Weiterschreiben.
    /// </summary>
    Task<bool> CanChatPrivatelyAsync(Guid userId, Guid otherUserId, CancellationToken ct);

    /// <summary>Verlangt Lesezugriff. Für Nicht-Beteiligte <c>NotFound</c>, damit keine Existenz verraten wird.</summary>
    Task<Result<ConversationAccess>> RequireReadAsync(Guid userId, Guid conversationId, CancellationToken ct);

    /// <summary>
    /// Verlangt Schreibzugriff. Ist eine private Unterhaltung schreibgeschützt, antwortet die Methode mit einer neutralen
    /// Meldung, die nicht verrät, ob die Gruppe weggefallen ist oder jemand blockiert hat.
    /// </summary>
    Task<Result<ConversationAccess>> RequireWriteAsync(Guid userId, Guid conversationId, CancellationToken ct);
}
