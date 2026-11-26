using Messenger.Application.Common;
using Messenger.Domain.Groups;

namespace Messenger.Application.Groups;

/// <summary>Änderungen, die ein Mitglied an seiner eigenen Mitgliedschaft vornimmt. Rechte prüft <see cref="IGroupAuthorizer"/>.</summary>
public interface IGroupCommandService
{
    /// <summary>
    /// Verlässt die Gruppe. Der Austritt ist endgültig: Die Gruppe wird dem Nutzer nie wieder automatisch zugeordnet.
    /// Ist der Nutzer Admin, übernimmt ein Moderator, sonst das dienstälteste Mitglied. Verlässt das letzte Mitglied
    /// die Gruppe, wird sie archiviert (nichts wird gelöscht).
    /// </summary>
    Task<Result> LeaveAsync(Guid userId, Guid groupId, CancellationToken ct);

    /// <summary>Schaltet die Gruppe für den Nutzer stumm oder hebt die Stummschaltung auf. Wiederholen ändert nichts.</summary>
    Task<Result> SetMutedAsync(Guid userId, Guid groupId, bool muted, CancellationToken ct);

    /// <summary>Ändert Name und Beschreibung. Nur Admins (<c>EditGroupInfo</c>).</summary>
    Task<Result> UpdateInfoAsync(Guid userId, Guid groupId, string name, string? description, CancellationToken ct);

    /// <summary>
    /// Ernennt ein Mitglied zum Moderator oder entzieht die Rolle. Nur Admins (<c>ManageRoles</c>), nur gegen Mitglieder
    /// und Moderatoren, nie gegen sich selbst oder einen anderen Admin. Wiederholen ändert nichts.
    /// </summary>
    Task<Result> SetMemberRoleAsync(Guid userId, Guid groupId, Guid targetUserId, GroupRole newRole, CancellationToken ct);
}
