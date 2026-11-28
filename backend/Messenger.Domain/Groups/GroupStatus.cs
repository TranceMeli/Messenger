namespace Messenger.Domain.Groups;

public enum GroupStatus
{
    Active = 0,

    /// <summary>Länger ohne Nachrichten (ruhig). Die Gruppe bleibt bestehen, eine neue Nachricht macht sie wieder aktiv. Es gibt keine automatische Löschung.</summary>
    Inactive = 1,

    Archived = 2,
}
