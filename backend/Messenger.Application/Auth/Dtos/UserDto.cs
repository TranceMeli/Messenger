namespace Messenger.Application.Auth.Dtos;

/// <param name="IsAppModerator">Ob die Person zum Moderationsteam der ganzen App gehört (ADR-010).</param>
public sealed record UserDto(Guid Id, string Email, string DisplayName, bool IsAppModerator = false);
