using Messenger.Application.Matching;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using Messenger.Domain.Messaging;
using Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messenger.Infrastructure.Matching;

/// <summary>
/// Verbindet die reine Matching-Engine mit der Datenbank: lädt Pool und Gruppen, lässt die Engine entscheiden
/// und speichert das Ergebnis. Die Entscheidungslogik selbst steckt vollständig in der Engine.
/// </summary>
public sealed class MatchingRunService(
    AppDbContext db,
    IOptions<MatchingOptions> options,
    IMatchingRunState state,
    IChatEvents events,
    TimeProvider time,
    ILogger<MatchingRunService> logger) : IMatchingRunService
{
    /// <summary>
    /// Verhindert, dass zwei Läufe gleichzeitig dieselben wartenden Nutzer verteilen und dass ein Austritt mitten im Lauf
    /// passiert (siehe <see cref="MatchingGate"/>). Zusätzlich schützt der eindeutige Index auf aktive Mitgliedschaften
    /// vor doppelten Einträgen.
    /// </summary>
    private static SemaphoreSlim Gate => MatchingGate.Semaphore;

    // Wer in diesem Lauf einer Gruppe zugeordnet wurde. Die Clients erfahren das erst nach dem Speichern.
    private readonly List<(Guid GroupId, Guid UserId)> _joined = [];

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<MatchingRunResult> RunAsync(CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var result = await RunCoreAsync(ct);
            await transaction.CommitAsync(ct);

            foreach (var (groupId, userId) in _joined)
            {
                await events.GroupMemberJoinedAsync(groupId, userId, ct);
            }

            _joined.Clear();
            state.Record(Now);
            if (result.TotalAssigned > 0)
            {
                logger.LogInformation(
                    "Matching-Lauf: {Existing} Nutzer bestehenden Gruppen zugeordnet, {Created} Gruppen angelegt ({InNew} Nutzer), {Waiting} warten weiter.",
                    result.AssignedToExistingGroups, result.GroupsCreated, result.UsersInNewGroups, result.UsersStillWaiting);
            }

            return result;
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<MatchingRunResult> RunCoreAsync(CancellationToken ct)
    {
        var now = Now;
        var data = await LoadAsync(ct);
        var engine = new MatchingEngine(options.Value, data.Catalog);

        // Wartende Nutzer: Onboarding fertig, Zuordnung erlaubt, noch keine aktive Gruppe. Wer länger wartet, kommt zuerst dran.
        var pool = data.Candidates
            .Where(c => engine.IsEligible(c.Profile) && !data.UsersInGroups.Contains(c.Profile.UserId))
            .OrderBy(c => c.OnboardingCompletedAt)
            .ThenBy(c => c.Profile.UserId)
            .Select(c => c.Profile)
            .ToList();

        // 1. Wartende Nutzer in bestehende Gruppen einsortieren.
        var assignedToExisting = new HashSet<Guid>();
        var woken = new HashSet<Guid>();
        foreach (var candidate in pool)
        {
            // Zu kleine Gruppen (z. B. nach Austritten) haben Vorrang: Wer dort passt, kommt dorthin, auch wenn eine
            // andere Gruppe etwas besser passen würde. Nur ohne passende kleine Gruppe zählen alle.
            var understaffed = data.Groups.Values.Where(g => engine.IsUnderstaffed(g.ActiveCount)).ToList();
            var ranking = engine.RankGroups(candidate, understaffed.Select(g => g.ToProfile()));
            if (ranking.Count == 0)
            {
                ranking = engine.RankGroups(candidate, data.Groups.Values.Select(g => g.ToProfile()));
            }

            if (ranking.Count == 0)
            {
                continue;
            }

            var (group, score) = ranking[0];
            AddMember(group.GroupId, candidate, score, GroupRole.Member, now);
            data.Groups[group.GroupId].Members.Add(candidate);
            await WakeGroupAsync(group.GroupId, woken, now, ct);
            assignedToExisting.Add(candidate.UserId);
        }

        // 2. Aus dem Rest neue Gruppen bilden (Kaltstart).
        var remaining = pool.Where(c => !assignedToExisting.Contains(c.UserId)).ToList();
        var proposals = engine.ProposeGroups(remaining);
        var takenNames = data.GroupNames.ToHashSet();
        var usersInNewGroups = 0;
        foreach (var proposal in proposals)
        {
            CreateGroup(proposal, data, takenNames, now);
            usersInNewGroups += proposal.MemberIds.Count;
        }

        await db.SaveChangesAsync(ct);

        return new MatchingRunResult(
            assignedToExisting.Count,
            proposals.Count,
            usersInNewGroups,
            pool.Count - assignedToExisting.Count - usersInNewGroups);
    }

    /// <summary>Ein Beitritt ist ein Lebenszeichen: Die Gruppe ist nicht mehr ruhig, und ihre Aktivität ist aktuell.</summary>
    private async Task WakeGroupAsync(Guid groupId, HashSet<Guid> alreadyDone, DateTime now, CancellationToken ct)
    {
        if (!alreadyDone.Add(groupId))
        {
            return;
        }

        await db.Groups.Where(g => g.Id == groupId).ExecuteUpdateAsync(s => s
            .SetProperty(g => g.LastActivityAt, now)
            .SetProperty(g => g.Status, g => g.Status == GroupStatus.Inactive ? GroupStatus.Active : g.Status), ct);
    }

    private void CreateGroup(GroupProposal proposal, RunData data, ISet<string> takenNames, DateTime now)
    {
        var sharedNames = proposal.SharedInterestIds.Select(data.Catalog.InterestName).ToList();
        var categoryName = proposal.DominantCategoryId is { } category ? data.Catalog.CategoryName(category) : null;

        var group = new Group
        {
            Name = GroupNamer.NameFor(sharedNames, categoryName, takenNames),
            Topic = GroupTopicResolver.Resolve(proposal.DominantCategoryId, proposal.SharedInterestIds, data.InterestKeys, data.CategoryKeys),
            Mode = proposal.Mode,
            TargetSize = proposal.TargetSize,
            Status = GroupStatus.Active,
            CreatedAt = now,
            LastActivityAt = now,
            Interests = proposal.SharedInterestIds.Select(id => new GroupInterest { InterestId = id }).ToList(),
        };
        db.Groups.Add(group);
        // Jede Gruppe bekommt ihren Chat in derselben Transaktion. Ältere Gruppen werden beim ersten Zugriff versorgt.
        db.Conversations.Add(Conversation.ForGroup(group.Id, now));

        for (var index = 0; index < proposal.MemberIds.Count; index++)
        {
            var userId = proposal.MemberIds[index];
            var candidate = data.Candidates.First(c => c.Profile.UserId == userId).Profile;
            // Wer am längsten gewartet hat, verwaltet die Gruppe, bis in Phase 4 Rollen vergeben werden können.
            var role = index == 0 ? GroupRole.Admin : GroupRole.Member;
            AddMember(group.Id, candidate, proposal.MemberScores[userId], role, now);
        }
    }

    private void AddMember(Guid groupId, CandidateProfile candidate, MatchScore score, GroupRole role, DateTime now)
    {
        var result = new MatchingResult
        {
            UserId = candidate.UserId,
            GroupId = groupId,
            Mode = candidate.Mode,
            Score = score.Value,
            Reasons = score.Reasons.ToList(),
            CreatedAt = now,
        };
        db.MatchingResults.Add(result);
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = candidate.UserId, Role = role, JoinedAt = now });
        _joined.Add((groupId, candidate.UserId));
        db.GroupAssignments.Add(new GroupAssignment
        {
            UserId = candidate.UserId,
            GroupId = groupId,
            MatchingResultId = result.Id,
            AssignedAt = now,
        });
        db.GroupJoinHistory.Add(new GroupJoinHistory
        {
            UserId = candidate.UserId,
            GroupId = groupId,
            Event = GroupJoinEvent.Joined,
            OccurredAt = now,
        });
    }

    // --- Daten laden -------------------------------------------------------------------------------------------

    private async Task<RunData> LoadAsync(CancellationToken ct)
    {
        var categories = await db.InterestCategories.AsNoTracking().ToListAsync(ct);
        var interests = await db.Interests.AsNoTracking().ToListAsync(ct);
        var goals = await db.ConversationGoals.AsNoTracking().ToListAsync(ct);
        var catalog = new MatchingCatalog(
            interests.ToDictionary(i => i.Id, i => i.Name),
            interests.ToDictionary(i => i.Id, i => i.CategoryId),
            categories.ToDictionary(c => c.Id, c => c.Name),
            goals.ToDictionary(g => g.Id, g => g.Name));

        var preferences = await db.MatchingPreferences.AsNoTracking()
            .Where(p => p.OnboardingCompletedAt != null)
            .ToListAsync(ct);

        var interestRows = await (
                from ui in db.UserInterests
                join p in db.MatchingPreferences on ui.UserId equals p.UserId
                where p.OnboardingCompletedAt != null
                select new { ui.UserId, ui.InterestId })
            .AsNoTracking().ToListAsync(ct);
        var goalRows = await (
                from ug in db.UserGoals
                join p in db.MatchingPreferences on ug.UserId equals p.UserId
                where p.OnboardingCompletedAt != null
                select new { ug.UserId, ug.GoalId })
            .AsNoTracking().ToListAsync(ct);
        var leftRows = await db.GroupJoinHistory.AsNoTracking()
            // Wer ausgetreten ist oder entfernt wurde, bekommt diese Gruppe nie wieder automatisch zugeordnet.
            .Where(h => h.Event == GroupJoinEvent.Left || h.Event == GroupJoinEvent.Removed)
            .Select(h => new { h.UserId, h.GroupId })
            .ToListAsync(ct);

        // Blockaden gelten in beide Richtungen: Jeder bekommt die Nutzer, die er blockiert hat, und die, die ihn blockiert haben.
        var blockRows = await db.UserBlocks.AsNoTracking()
            .Select(b => new { b.BlockerId, b.BlockedUserId })
            .ToListAsync(ct);
        var blockedByUser = blockRows
            .SelectMany(b => new[] { (User: b.BlockerId, Other: b.BlockedUserId), (User: b.BlockedUserId, Other: b.BlockerId) })
            .ToLookup(x => x.User, x => x.Other);

        var interestsByUser = interestRows.ToLookup(r => r.UserId, r => r.InterestId);
        var goalsByUser = goalRows.ToLookup(r => r.UserId, r => r.GoalId);
        var leftByUser = leftRows.ToLookup(r => r.UserId, r => r.GroupId);

        var candidates = preferences
            .Select(p => new Candidate(
                new CandidateProfile(
                    p.UserId,
                    interestsByUser[p.UserId].ToHashSet(),
                    goalsByUser[p.UserId].ToHashSet(),
                    p.Mode,
                    p.GroupSize,
                    p.Openness,
                    p.Intensity,
                    p.ActivityTimes,
                    p.AllowAssignments,
                    leftByUser[p.UserId].ToHashSet(),
                    blockedByUser[p.UserId].ToHashSet()),
                p.OnboardingCompletedAt!.Value))
            .ToList();
        var byUser = candidates.ToDictionary(c => c.Profile.UserId, c => c.Profile);

        var activeMembers = await db.GroupMembers.AsNoTracking()
            .Where(m => m.Status == GroupMemberStatus.Active)
            .Select(m => new { m.GroupId, m.UserId })
            .ToListAsync(ct);
        var usersInGroups = activeMembers.Select(m => m.UserId).ToHashSet();

        var openGroups = await db.Groups.AsNoTracking()
            .Where(g => g.Status != GroupStatus.Archived)
            .Select(g => new { g.Id, g.TargetSize })
            .ToListAsync(ct);
        var membersByGroup = activeMembers.ToLookup(m => m.GroupId, m => m.UserId);
        var groups = openGroups.ToDictionary(
            g => g.Id,
            g => new GroupState(
                g.Id,
                g.TargetSize,
                // Mitglieder ohne abgeschlossenes Matching-Profil kann die Engine nicht bewerten und lässt sie außen vor.
                membersByGroup[g.Id].Where(byUser.ContainsKey).Select(id => byUser[id]).ToList(),
                membersByGroup[g.Id].Count()));

        var groupNames = await db.Groups.AsNoTracking().Select(g => g.Name).ToListAsync(ct);

        return new RunData(
            catalog,
            candidates,
            usersInGroups,
            groups,
            groupNames,
            interests.ToDictionary(i => i.Id, i => i.Key),
            categories.ToDictionary(c => c.Id, c => c.Key));
    }

    private sealed record Candidate(CandidateProfile Profile, DateTime OnboardingCompletedAt);

    private sealed class GroupState(Guid id, int targetSize, List<CandidateProfile> members, int activeCount)
    {
        // Mitglieder ohne bewertbares Profil zählen für „zu klein“ mit, tauchen in Members aber nicht auf.
        private readonly int _unprofiled = activeCount - members.Count;

        public Guid Id { get; } = id;
        public List<CandidateProfile> Members { get; } = members;

        /// <summary>Alle aktiven Mitglieder inklusive der in diesem Lauf neu zugeordneten.</summary>
        public int ActiveCount => _unprofiled + Members.Count;
        public GroupProfile ToProfile() => new(Id, targetSize, Members.ToList());
    }

    private sealed record RunData(
        MatchingCatalog Catalog,
        List<Candidate> Candidates,
        HashSet<Guid> UsersInGroups,
        Dictionary<Guid, GroupState> Groups,
        List<string> GroupNames,
        Dictionary<int, string> InterestKeys,
        Dictionary<int, string> CategoryKeys);
}
