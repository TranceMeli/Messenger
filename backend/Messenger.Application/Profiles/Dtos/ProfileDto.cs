namespace Messenger.Application.Profiles.Dtos;

public sealed record ProfileDto(
    Guid UserId,
    string Email,
    string DisplayName,
    string? Bio,
    string? AvatarUrl,
    string Language,
    string TimeZone,
    bool ShowBio,
    bool ShowLanguageAndTimeZone,
    bool ShowLastSeen);
