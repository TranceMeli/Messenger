using Messenger.Application.Common;
using Messenger.Domain.Groups;

namespace Messenger.Application.Groups;

/// <summary>
/// Die einzige Stelle, die entscheidet, ob ein Nutzer in einer Gruppe etwas tun darf. Jeder Endpunkt, der eine Gruppe
/// berührt, geht durch diesen Prüfer. Das Frontend darf Schaltflächen ausblenden, die Prüfung bleibt aber immer hier.
/// </summary>
public interface IGroupAuthorizer
{
    /// <summary>Rolle und Rechte des Nutzers in der Gruppe, oder <c>null</c>, wenn er dort kein aktives Mitglied ist.</summary>
    Task<GroupAccess?> GetAccessAsync(Guid userId, Guid groupId, CancellationToken ct);

    /// <summary>
    /// Verlangt ein Recht in der Gruppe. Wer kein aktives Mitglied ist, bekommt <c>NotFound</c> und damit keinen Hinweis,
    /// dass es die Gruppe gibt. Aktive Mitglieder ohne das Recht bekommen <c>Forbidden</c>.
    /// </summary>
    Task<Result<GroupAccess>> RequireAsync(Guid userId, Guid groupId, GroupPermission permission, CancellationToken ct);

    /// <summary>
    /// Wie <see cref="RequireAsync"/>, prüft aber zusätzlich, dass der Nutzer gegen das Zielmitglied vorgehen darf
    /// (nur gegen niedrigere Rollen, nicht gegen sich selbst). Ein Ziel, das nicht aktiv in der Gruppe ist, ergibt <c>NotFound</c>.
    /// </summary>
    Task<Result<GroupAccess>> RequireOnMemberAsync(
        Guid userId, Guid groupId, Guid targetUserId, GroupPermission permission, CancellationToken ct);
}
