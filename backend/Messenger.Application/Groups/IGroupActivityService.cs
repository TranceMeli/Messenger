namespace Messenger.Application.Groups;

public interface IGroupActivityService
{
    /// <summary>
    /// Markiert Gruppen, in denen länger nichts passiert ist, als ruhig (<c>Inactive</c>). Gibt die Zahl der neu markierten
    /// Gruppen zurück. Wiederholen ändert nichts.
    /// </summary>
    Task<int> MarkQuietGroupsAsync(CancellationToken ct);
}
