namespace Messenger.Domain.Groups;

/// <summary>Rollen einer Gruppe. Welche Rechte sie geben, steht zentral in <see cref="GroupPermissions"/> und wird auf dem Server geprüft.</summary>
public enum GroupRole
{
    Member = 0,
    Moderator = 1,
    Admin = 2,
}
