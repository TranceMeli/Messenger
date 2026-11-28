using Messenger.Application.Auth;
using Messenger.Application.Auth.Dtos;
using Messenger.Application.Common;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Auth;

public sealed class DeviceService(AppDbContext db, TimeProvider time) : IDeviceService
{
    public async Task<IReadOnlyList<DeviceDto>> ListAsync(Guid userId, Guid? currentDeviceId, CancellationToken ct)
    {
        var devices = await db.Devices
            .Where(d => d.UserId == userId && d.RevokedAt == null)
            .ToListAsync(ct);

        return devices
            .OrderByDescending(d => d.LastSeenAt)
            .Select(d => new DeviceDto(d.Id, d.Platform.ToString(), d.Name, d.CreatedAt, d.LastSeenAt, d.Id == currentDeviceId))
            .ToList();
    }

    public async Task<Result> RevokeAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        // Fremde Geräte werden wie nicht vorhandene behandelt, damit keine Existenz verraten wird.
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId, ct);
        if (device is null)
        {
            return Result.Failure(new Error(ErrorCode.NotFound, "Gerät nicht gefunden."));
        }

        await RevokeAsync(device, ct);
        return Result.Success();
    }

    public async Task<Result<int>> RevokeOthersAsync(Guid userId, Guid currentDeviceId, CancellationToken ct)
    {
        var others = await db.Devices
            .Where(d => d.UserId == userId && d.Id != currentDeviceId && d.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var device in others)
        {
            await RevokeAsync(device, ct);
        }

        return others.Count;
    }

    private async Task RevokeAsync(Domain.Users.Device device, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        device.RevokedAt ??= now;
        await db.SaveChangesAsync(ct);
        // Ein abgemeldetes Gerät bekommt keine Mitteilungen mehr.
        await db.PushSubscriptions.Where(s => s.DeviceId == device.Id).ExecuteDeleteAsync(ct);
        await db.RefreshTokens
            .Where(t => t.DeviceId == device.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }
}
