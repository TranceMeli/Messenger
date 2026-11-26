using Messenger.Application.Common;
using Messenger.Application.Profiles;
using Messenger.Application.Profiles.Dtos;
using Messenger.Domain.Users;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Profiles;

public sealed class ProfileService(AppDbContext db, TimeProvider time) : IProfileService
{
    public async Task<Result<ProfileDto>> GetAsync(Guid userId, CancellationToken ct)
    {
        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null)
        {
            return new Error(ErrorCode.NotFound, "Profil nicht gefunden.");
        }

        return await MapAsync(profile, ct);
    }

    public async Task<Result<ProfileDto>> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var profile = await db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null)
        {
            return new Error(ErrorCode.NotFound, "Profil nicht gefunden.");
        }

        profile.DisplayName = request.DisplayName.Trim();
        profile.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        profile.Language = request.Language;
        profile.TimeZone = request.TimeZone;
        profile.ShowBio = request.ShowBio;
        profile.ShowLanguageAndTimeZone = request.ShowLanguageAndTimeZone;
        profile.ShowLastSeen = request.ShowLastSeen;
        profile.UpdatedAt = time.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(ct);
        return await MapAsync(profile, ct);
    }

    private async Task<ProfileDto> MapAsync(UserProfile p, CancellationToken ct)
    {
        var email = await db.Users.Where(u => u.Id == p.UserId).Select(u => u.Email!).FirstAsync(ct);
        return new ProfileDto(p.UserId, email, p.DisplayName, p.Bio, p.AvatarUrl, p.Language, p.TimeZone,
            p.ShowBio, p.ShowLanguageAndTimeZone, p.ShowLastSeen);
    }
}
