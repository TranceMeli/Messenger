using System.Threading.Channels;
using Messenger.Application.Push;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Push;

/// <summary>Die Warteschlange zwischen dem Senden einer Nachricht und der Zustellung der Mitteilungen.</summary>
public sealed class PushQueue(IOptions<PushOptions> options) : IPushQueue
{
    private readonly Channel<PushJob> _channel = Channel.CreateBounded<PushJob>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public ChannelReader<PushJob> Reader => _channel.Reader;

    public void Enqueue(PushJob job)
    {
        // Ohne Schlüssel gibt es keine Mitteilungen, dann auch keine Arbeit.
        if (options.Value.Enabled)
        {
            _channel.Writer.TryWrite(job);
        }
    }
}

/// <summary>
/// Stellt Mitteilungen zu neuen Nachrichten zu, im Hintergrund, damit das Senden nie darauf wartet und nie daran scheitert.
/// Wer sie bekommt, bestimmt die Datenbank im Moment der Zustellung: aktive Mitglieder, ohne den Absender, ohne
/// Stummgeschaltete und ohne Personen, die den Absender blockiert haben.
/// </summary>
public sealed class PushDeliveryService(
    PushQueue queue, IServiceScopeFactory scopes, IPushSender sender, ILogger<PushDeliveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await DeliverAsync(job, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Mitteilungen für eine Nachricht konnten nicht vorbereitet werden.");
            }
        }
    }

    internal async Task DeliverAsync(PushJob job, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var conversation = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == job.ConversationId, ct);
        if (conversation is null)
        {
            return;
        }

        var recipients = await RecipientsAsync(db, conversation, job.SenderId, ct);
        if (recipients.Count == 0)
        {
            return;
        }

        var subscriptions = await (
                from s in db.PushSubscriptions.AsNoTracking()
                join d in db.Devices.AsNoTracking() on s.DeviceId equals d.Id
                where recipients.Contains(s.UserId) && d.RevokedAt == null
                select s)
            .ToListAsync(ct);
        if (subscriptions.Count == 0)
        {
            return;
        }

        var (groupName, senderName) = await TitleNamesAsync(db, conversation, job.SenderId, ct);
        // Jede Person bekommt den festen Satz der Mitteilung in der Sprache aus ihrem Profil.
        var subscribers = subscriptions.Select(s => s.UserId).Distinct().ToList();
        var languages = await db.UserProfiles.AsNoTracking()
            .Where(p => subscribers.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.Language, ct);
        var gone = new List<Guid>();
        await Parallel.ForEachAsync(subscriptions, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (s, token) =>
        {
            var lang = languages.GetValueOrDefault(s.UserId) == "en" ? "en" : "de";
            var payload = new PushPayload("message", Title(conversation, groupName, senderName, lang), conversation.Id, lang);
            if (await sender.SendAsync(new PushTarget(s.Endpoint, s.P256dh, s.Auth), payload, token) == PushOutcome.Gone)
            {
                lock (gone)
                {
                    gone.Add(s.Id);
                }
            }
        });

        // Abgelaufene Abonnements räumen sich so selbst weg.
        if (gone.Count > 0)
        {
            await db.PushSubscriptions.Where(s => gone.Contains(s.Id)).ExecuteDeleteAsync(ct);
        }
    }

    /// <summary>Wer eine Mitteilung bekommt: alle, die den Chat lesen dürfen, außer dem Absender, Stummen und Blockierenden.</summary>
    private static async Task<List<Guid>> RecipientsAsync(AppDbContext db, Conversation conversation, Guid senderId, CancellationToken ct)
    {
        List<Guid> candidates;
        HashSet<Guid> muted;
        if (conversation.Type == ConversationType.Group)
        {
            var members = await db.GroupMembers.AsNoTracking()
                .Where(m => m.GroupId == conversation.GroupId && m.Status == GroupMemberStatus.Active && m.UserId != senderId)
                .Select(m => new { m.UserId, m.IsMuted })
                .ToListAsync(ct);
            candidates = members.Select(m => m.UserId).ToList();
            muted = members.Where(m => m.IsMuted).Select(m => m.UserId).ToHashSet();
        }
        else
        {
            var other = conversation.UserAId == senderId ? conversation.UserBId : conversation.UserAId;
            if (other is not { } otherId)
            {
                return [];
            }

            candidates = [otherId];
            muted = (await db.ConversationMembers.AsNoTracking()
                .Where(m => m.ConversationId == conversation.Id && m.UserId == otherId && m.IsMuted)
                .Select(m => m.UserId).ToListAsync(ct)).ToHashSet();
        }

        var blockers = (await db.UserBlocks.AsNoTracking()
            .Where(b => b.BlockedUserId == senderId && candidates.Contains(b.BlockerId))
            .Select(b => b.BlockerId).ToListAsync(ct)).ToHashSet();
        return candidates.Where(u => !muted.Contains(u) && !blockers.Contains(u)).ToList();
    }

    /// <summary>Die Namen für den Titel: der Gruppenname oder der Name des Absenders. Nie der Text der Nachricht.</summary>
    private static async Task<(string? Group, string? Sender)> TitleNamesAsync(
        AppDbContext db, Conversation conversation, Guid senderId, CancellationToken ct)
    {
        if (conversation.Type == ConversationType.Group)
        {
            var group = await db.Groups.AsNoTracking().Where(g => g.Id == conversation.GroupId).Select(g => g.Name).FirstOrDefaultAsync(ct);
            return (group, null);
        }

        var name = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == senderId).Select(p => p.DisplayName).FirstOrDefaultAsync(ct);
        return (null, name);
    }

    /// <summary>„Neue Nachricht in Gruppe“ / „New message in Gruppe“ oder „… von Name“ / „… from Name“, je nach Sprache.</summary>
    internal static string Title(Conversation conversation, string? group, string? sender, string lang)
    {
        var english = lang == "en";
        if (conversation.Type == ConversationType.Group)
        {
            return english ? $"New message in {group ?? "your group"}" : $"Neue Nachricht in {group ?? "deiner Gruppe"}";
        }

        return english ? $"New message from {sender ?? "a member"}" : $"Neue Nachricht von {sender ?? "einem Mitglied"}";
    }
}
