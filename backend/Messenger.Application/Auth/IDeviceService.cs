using Messenger.Application.Auth.Dtos;
using Messenger.Application.Common;

namespace Messenger.Application.Auth;

public interface IDeviceService
{
    Task<IReadOnlyList<DeviceDto>> ListAsync(Guid userId, Guid? currentDeviceId, CancellationToken ct);
    Task<Result> RevokeAsync(Guid userId, Guid deviceId, CancellationToken ct);
    Task<Result<int>> RevokeOthersAsync(Guid userId, Guid currentDeviceId, CancellationToken ct);
}
