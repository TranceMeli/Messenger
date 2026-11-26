namespace Messenger.Domain.Groups;

public enum GroupStatus
{
    Active = 0,

    /// <summary>Länger ruhig. Die Gruppe bleibt bestehen und wird später geprüft. Es gibt keine automatische Löschung.</summary>
    Inactive = 1,

    Archived = 2,
}
