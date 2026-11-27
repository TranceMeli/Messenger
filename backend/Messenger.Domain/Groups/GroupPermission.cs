namespace Messenger.Domain.Groups;

/// <summary>
/// Alles, was ein Mitglied in einer Gruppe tun darf oder nicht. Die Zuordnung zu Rollen steht ausschließlich in
/// <see cref="GroupPermissions"/>. Endpunkte prüfen Rechte, nie Rollen direkt (Prompt 5.4).
/// </summary>
public enum GroupPermission
{
    /// <summary>Die Gruppe und ihre Mitgliederliste sehen.</summary>
    ViewGroup = 0,

    Leave = 1,
    Mute = 2,

    /// <summary>Ein anderes Mitglied der Gruppe melden.</summary>
    ReportMember = 3,

    /// <summary>Meldungen zu dieser Gruppe einsehen.</summary>
    ViewReports = 4,

    /// <summary>Über Meldungen entscheiden: abweisen, verwarnen.</summary>
    ResolveReports = 5,

    /// <summary>Mitglieder aus der Gruppe entfernen.</summary>
    RemoveMembers = 6,

    /// <summary>Name und Beschreibung der Gruppe ändern.</summary>
    EditGroupInfo = 7,

    /// <summary>Moderatoren ernennen oder ihnen die Rolle entziehen.</summary>
    ManageRoles = 8,

    /// <summary>Nachrichten anderer im Gruppenchat für alle löschen. Gilt nur gegenüber niedrigeren Rollen (siehe <c>CanActOn</c>).</summary>
    DeleteMessages = 9,
}
