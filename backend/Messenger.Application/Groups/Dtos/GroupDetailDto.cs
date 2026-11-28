namespace Messenger.Application.Groups.Dtos;

/// <param name="MyRole">Rolle des Anfragenden. Zusammen mit <paramref name="Permissions"/> steuert sie, was die Oberfläche anbietet.</param>
/// <param name="Permissions">Rechte des Anfragenden in dieser Gruppe (nur Anzeigehilfe, geprüft wird immer serverseitig).</param>
public sealed record GroupDetailDto(
    Guid Id,
    string Name,
    string? Description,
    string Topic,
    int MemberCount,
    bool SeeksMembers,
    DateTime CreatedAt,
    IReadOnlyList<string> Interests,
    string MyRole,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<GroupMemberDto> Members);

/// <summary>
/// Ein Mitglied, wie andere Mitglieder es sehen. Bio, Sprache, Zeitzone und „Zuletzt online“ erscheinen nur, wenn das
/// Mitglied sie im Profil freigegeben hat. Die E-Mail-Adresse wird nie ausgeliefert.
/// </summary>
public sealed record GroupMemberDto(
    Guid UserId,
    string DisplayName,
    string Role,
    DateTime JoinedAt,
    bool IsMe,
    string? Bio,
    string? Language,
    string? TimeZone,
    DateTime? LastSeenDay = null);
