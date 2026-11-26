namespace Messenger.Domain.Groups;

/// <summary>Rollen einer Gruppe. Berechtigungen werden in Phase 4 zentral definiert und serverseitig geprüft.</summary>
public enum GroupRole
{
    Member = 0,
    Moderator = 1,
    Admin = 2,
}
