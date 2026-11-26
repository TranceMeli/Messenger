namespace Messenger.Application.Groups.Dtos;

/// <summary>
/// Rolle und Rechte des angemeldeten Nutzers in einer Gruppe. Das Frontend nutzt sie nur, um Schaltflächen
/// ein- oder auszublenden. Durchgesetzt werden die Rechte immer auf dem Server.
/// </summary>
public sealed record GroupPermissionsDto(Guid GroupId, string Role, IReadOnlyList<string> Permissions);
