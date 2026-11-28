using Messenger.Application.Common;
using Messenger.Application.Profiles;
using Messenger.Domain.Users;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Profiles;

public sealed class SettingsService(AppDbContext db, TimeProvider time) : ISettingsService
{
    public async Task<SettingsDto> GetAsync(Guid userId, CancellationToken ct)
    {
        var row = await db.UserSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        return row is null ? new SettingsDto(true, true) : new SettingsDto(row.SendReadReceipts, row.SendTyping);
    }

    public async Task<Result<SettingsDto>> UpdateAsync(Guid userId, UpdateSettingsRequest request, CancellationToken ct)
    {
        var row = await db.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (row is null)
        {
            row = new UserSettings { UserId = userId };
            db.UserSettings.Add(row);
        }

        row.SendReadReceipts = request.SendReadReceipts;
        row.SendTyping = request.SendTyping;
        row.UpdatedAt = time.GetUtcNow().UtcDateTime;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Zwei Geräte haben zugleich die erste Zeile angelegt. Die zweite Anfrage aktualisiert die vorhandene.
            db.ChangeTracker.Clear();
            var existing = await db.UserSettings.FirstAsync(s => s.UserId == userId, ct);
            existing.SendReadReceipts = request.SendReadReceipts;
            existing.SendTyping = request.SendTyping;
            existing.UpdatedAt = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }

        return new SettingsDto(request.SendReadReceipts, request.SendTyping);
    }

    /// <summary>
    /// Wer von diesen Personen keine Lesebestätigungen sendet, und wer keine Tippanzeige sendet. Wer keine Zeile hat,
    /// hat nichts abgeschaltet.
    /// </summary>
    internal static async Task<HashSet<Guid>> WithoutReceiptsAsync(AppDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        (await db.UserSettings.AsNoTracking().Where(s => userIds.Contains(s.UserId) && !s.SendReadReceipts)
            .Select(s => s.UserId).ToListAsync(ct)).ToHashSet();

    internal static async Task<HashSet<Guid>> WithoutTypingAsync(AppDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        (await db.UserSettings.AsNoTracking().Where(s => userIds.Contains(s.UserId) && !s.SendTyping)
            .Select(s => s.UserId).ToListAsync(ct)).ToHashSet();
}
