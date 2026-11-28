using System.Text;
using Messenger.Application.Common;
using Messenger.Application.Search;
using Messenger.Domain.Groups;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Messenger.Infrastructure.Search;

/// <summary>
/// Die Suche über die PostgreSQL-Tabelle <c>MessageSearch</c> (Migration „MessageSearch“, ADR-008). Trigger halten sie
/// aktuell, wenn Nachrichten entstehen, sich ändern oder gelöscht werden. Welche Treffer jemand sehen darf, entscheidet
/// dieser Dienst bei jeder Anfrage selbst: Der Index kennt nur Text, keine Rechte.
/// </summary>
public sealed class SearchService(AppDbContext db) : ISearchService
{
    private const char MatchStart = '\u0001';
    private const char MatchEnd = '\u0002';

    // Wie viele Kandidaten der Index liefert, bevor Sichtbarkeit und Blockaden gefiltert werden.
    private const int CandidateLimit = 200;

    private sealed record Row(Guid MessageId, string Snippet);

    private sealed record Conversation(Guid Id, ConversationType Type, Guid? GroupId, string Title, string? Topic, DateTime? VisibleFrom, bool IsArchived);

    public async Task<Result<SearchResultDto>> SearchAsync(Guid userId, string query, string type, int limit, CancellationToken ct)
    {
        var terms = SearchRules.Terms(query);
        if (terms.Count == 0)
        {
            return new Error(ErrorCode.Validation, $"Bitte gib mindestens {SearchRules.MinTermLength} Buchstaben oder Ziffern ein.");
        }

        var conversations = (await ConversationsOfAsync(userId, ct))
            .Where(c => type switch
            {
                "groups" => c.Type == ConversationType.Group,
                "direct" => c.Type == ConversationType.Direct,
                _ => true,
            })
            .ToDictionary(c => c.Id);

        var chats = FindChats(conversations.Values, terms);
        var (messages, hasMore) = await FindMessagesAsync(userId, terms, conversations, Math.Clamp(limit, 1, SearchRules.MaxLimit), ct);
        return new SearchResultDto(string.Join(' ', terms), chats, messages, hasMore);
    }

    // --- Chats -------------------------------------------------------------------------------------------------

    /// <summary>Alle Unterhaltungen, die der Nutzer noch sieht, samt Name, Beitrittszeit und Archivstand.</summary>
    private async Task<List<Conversation>> ConversationsOfAsync(Guid userId, CancellationToken ct)
    {
        var archived = (await db.ConversationMembers.AsNoTracking()
            .Where(m => m.UserId == userId && m.IsArchived)
            .Select(m => m.ConversationId).ToListAsync(ct)).ToHashSet();

        var groups = await (from m in db.GroupMembers.AsNoTracking()
                            join c in db.Conversations.AsNoTracking() on m.GroupId equals c.GroupId
                            where m.UserId == userId && m.Status == GroupMemberStatus.Active
                            select new { c.Id, c.GroupId, m.Group!.Name, Topic = m.Group.Topic.ToString(), m.JoinedAt }).ToListAsync(ct);

        var directs = await db.Conversations.AsNoTracking()
            .Where(c => c.Type == ConversationType.Direct && (c.UserAId == userId || c.UserBId == userId))
            .Select(c => new { c.Id, Other = c.UserAId == userId ? c.UserBId!.Value : c.UserAId!.Value })
            .ToListAsync(ct);
        var otherIds = directs.Select(d => d.Other).ToList();
        var names = await db.UserProfiles.AsNoTracking()
            .Where(p => otherIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);

        return
        [
            .. groups.Select(g => new Conversation(g.Id, ConversationType.Group, g.GroupId, g.Name, g.Topic, g.JoinedAt, archived.Contains(g.Id))),
            .. directs.Select(d => new Conversation(d.Id, ConversationType.Direct, null, names.GetValueOrDefault(d.Other, "Mitglied"), null, null, archived.Contains(d.Id))),
        ];
    }

    private static List<ChatHitDto> FindChats(IEnumerable<Conversation> conversations, IReadOnlyList<string> terms) =>
        conversations
            // Alle Wörter müssen im Namen vorkommen, Groß- und Kleinschreibung zählt nicht.
            .Where(c => terms.All(t => c.Title.Contains(t, StringComparison.CurrentCultureIgnoreCase)))
            .OrderBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(10)
            .Select(c => new ChatHitDto(c.Id, c.Type.ToString(), c.Title, c.Topic, c.GroupId, c.IsArchived))
            .ToList();

    // --- Nachrichten -------------------------------------------------------------------------------------------

    private async Task<(List<MessageHitDto> Hits, bool HasMore)> FindMessagesAsync(
        Guid userId, IReadOnlyList<string> terms, IReadOnlyDictionary<Guid, Conversation> conversations, int limit, CancellationToken ct)
    {
        if (conversations.Count == 0)
        {
            return ([], false);
        }

        var rows = await QueryIndexAsync(terms, conversations.Keys, ct);
        if (rows.Count == 0)
        {
            return ([], false);
        }

        var ids = rows.Select(r => r.MessageId).ToList();
        var messages = await db.Messages.AsNoTracking().Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        var blocked = (await db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == userId).Select(b => b.BlockedUserId).ToListAsync(ct)).ToHashSet();
        var attachments = await db.MessageAttachments.AsNoTracking()
            .Where(a => ids.Contains(a.MessageId))
            .ToDictionaryAsync(a => a.MessageId, a => a.FileName, ct);
        var senderIds = messages.Values.Select(m => m.SenderId).Distinct().ToList();
        var names = await db.UserProfiles.AsNoTracking()
            .Where(p => senderIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.DisplayName, ct);

        var hits = new List<MessageHitDto>();
        foreach (var row in rows)
        {
            if (!messages.TryGetValue(row.MessageId, out var m)
                || m.IsDeleted
                || !conversations.TryGetValue(m.ConversationId, out var conversation)
                // Wer später beigetreten ist, sieht den früheren Verlauf nicht, auch nicht über die Suche.
                || (conversation.VisibleFrom is { } from && m.CreatedAt < from)
                || blocked.Contains(m.SenderId))
            {
                continue;
            }

            hits.Add(new MessageHitDto(
                m.ConversationId, conversation.Type.ToString(), conversation.Title, m.Seq, m.Id, m.SenderId,
                names.GetValueOrDefault(m.SenderId, "Mitglied"), m.SenderId == userId, m.CreatedAt,
                ParseSnippet(row.Snippet), attachments.GetValueOrDefault(m.Id), conversation.IsArchived));
        }

        // Der Index liefert nach Relevanz. Bei gleicher Güte kommt die neuere Nachricht zuerst, das ist die Reihenfolge des Index.
        return (hits.Take(limit).ToList(), hits.Count > limit || rows.Count >= CandidateLimit);
    }

    /// <summary>Fragt den Index nach Nachrichten der angegebenen Unterhaltungen, beste Treffer zuerst.</summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Der Suchbegriff wird nie roh übergeben. Er besteht nur aus Wörtern aus Buchstaben und Ziffern
    /// (<see cref="SearchRules.Terms"/>), jedes Wort bekommt <c>:*</c> (Anfang eines Wortes), alle müssen vorkommen.</item>
    /// <item>Die Textsuch-Konfiguration „weeoo“ (Migration) ignoriert Akzente und Groß-/Kleinschreibung. Sie stemmt
    /// bewusst nicht: Mit Wortanfängen verhält sich Stemming unvorhersehbar.</item>
    /// </list>
    /// </remarks>
    private async Task<List<Row>> QueryIndexAsync(IReadOnlyList<string> terms, IEnumerable<Guid> conversationIds, CancellationToken ct)
    {
        var query = string.Join(" & ", terms.Select(t => t + ":*"));
        var sql = @"SELECT s.""MessageId"" AS ""MessageId"",
                           ts_headline('weeoo', m.""Body"", q.query,
                               'StartSel=' || chr(1) || ', StopSel=' || chr(2) || ', MaxWords=14, MinWords=6, ShortWord=0') AS ""Snippet""
                    FROM ""MessageSearch"" s
                    JOIN ""Messages"" m ON m.""Id"" = s.""MessageId""
                    CROSS JOIN (SELECT to_tsquery('weeoo', @query) AS query) q
                    WHERE s.""ConversationId"" = ANY(@conversations) AND s.""Document"" @@ q.query
                    ORDER BY ts_rank(s.""Document"", q.query) DESC, m.""CreatedAt"" DESC
                    LIMIT @limit";
        var parameters = new object[]
        {
            new NpgsqlParameter("query", query),
            new NpgsqlParameter("conversations", conversationIds.ToArray()),
            new NpgsqlParameter("limit", CandidateLimit),
        };
        return await db.Database.SqlQueryRaw<Row>(sql, parameters).ToListAsync(ct);
    }

    /// <summary>Macht aus dem Auszug mit Steuerzeichen Stücke mit Markierung, damit die Oberfläche nie rohen Text als HTML einsetzen muss.</summary>
    internal static List<SnippetPart> ParseSnippet(string snippet)
    {
        var parts = new List<SnippetPart>();
        var buffer = new StringBuilder();
        var inMatch = false;
        void Flush()
        {
            if (buffer.Length > 0)
            {
                parts.Add(new SnippetPart(buffer.ToString(), inMatch));
                buffer.Clear();
            }
        }

        foreach (var c in snippet)
        {
            if (c == MatchStart)
            {
                Flush();
                inMatch = true;
            }
            else if (c == MatchEnd)
            {
                Flush();
                inMatch = false;
            }
            else
            {
                buffer.Append(c);
            }
        }

        Flush();
        return parts;
    }
}
