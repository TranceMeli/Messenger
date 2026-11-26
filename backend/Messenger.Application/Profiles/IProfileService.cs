using Messenger.Application.Common;
using Messenger.Application.Profiles.Dtos;

namespace Messenger.Application.Profiles;

public interface IProfileService
{
    Task<Result<ProfileDto>> GetAsync(Guid userId, CancellationToken ct);
    Task<Result<ProfileDto>> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct);
}
