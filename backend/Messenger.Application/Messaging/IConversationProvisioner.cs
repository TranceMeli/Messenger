namespace Messenger.Application.Messaging;

/// <summary>Legt Unterhaltungen an. Alle Methoden sind idempotent: Ein zweiter Aufruf liefert dieselbe Unterhaltung.</summary>
public interface IConversationProvisioner
{
    /// <summary>
    /// Der Gruppenchat der Gruppe. Neue Gruppen bekommen ihn beim Erstellen, ältere Gruppen beim ersten Zugriff.
    /// Gleichzeitige Aufrufe führen nicht zu zwei Chats (eindeutiger Index auf der Gruppe).
    /// </summary>
    Task<Guid> EnsureForGroupAsync(Guid groupId, CancellationToken ct);

    /// <summary>
    /// Die private Unterhaltung des Paars, unabhängig von der Reihenfolge der beiden. Die Methode prüft keine Rechte,
    /// ob die beiden schreiben dürfen, entscheidet der <see cref="IConversationAuthorizer"/>.
    /// </summary>
    Task<Guid> EnsureDirectAsync(Guid firstUserId, Guid secondUserId, CancellationToken ct, Guid? initiatorId = null);
}
