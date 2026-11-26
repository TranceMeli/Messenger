namespace Messenger.Application.Profiles.Dtos;

public sealed record UpdateProfileRequest(
    string DisplayName,
    string? Bio,
    string Language,
    string TimeZone,
    bool ShowBio,
    bool ShowLanguageAndTimeZone,
    bool ShowLastSeen);
