namespace Messenger.Domain.Matching.Engine;

// Gruppenbezogener Teil der Engine: Bewertung der Zusammensetzung und Bildung neuer Gruppen.
public sealed partial class MatchingEngine
{
    /// <summary>
    /// Bewertet die ganze Gruppe: Passen die Mitglieder zusammen, deckt sie verschiedene Themen ab, stimmt die Größe?
    /// Die Werte zeigen auch, ob eine bestehende Gruppe nach Ein- und Austritten noch sinnvoll zusammengesetzt ist.
    /// </summary>
    public GroupAssessment Assess(GroupProfile group)
    {
        var members = group.Members;
        if (members.Count == 0)
        {
            return new GroupAssessment(0, 0, 0, 0, []);
        }

        // Zusammenhalt: Wie gut passt jedes Mitglied zum Rest der Gruppe? Eine einzelne Person hat keinen.
        var cohesion = members.Count < 2
            ? 0
            : members.Average(member => Rate(member, WithoutMember(group, member)).Value);

        var interestWeights = Affinity.Frequency(members.Select(m => m.InterestIds), members.Count);
        var categories = interestWeights.Keys.Select(catalog.CategoryOf).OfType<int>().Distinct().Count();
        var diversity = Math.Min(1.0, (double)categories / Math.Max(1, catalog.CategoryNames.Count));

        var sizeFit = 1.0 - Math.Min(1.0, Math.Abs(members.Count - group.TargetSize) / (double)Math.Max(1, group.TargetSize));

        var weightSum = options.CohesionWeight + options.DiversityWeight + options.SizeFitWeight;
        var overall = weightSum <= 0
            ? 0
            : (options.CohesionWeight * cohesion + options.DiversityWeight * diversity + options.SizeFitWeight * sizeFit) / weightSum;

        var shared = interestWeights
            .Where(pair => pair.Value >= options.SharedThreshold)
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .Select(pair => pair.Key)
            .ToList();

        return new GroupAssessment(cohesion, diversity, sizeFit, overall, shared);
    }

    /// <summary>
    /// Bildet aus dem Pool wartender Nutzer neue Gruppen (ADR-003, Kaltstart). Die Reihenfolge der Eingabe gilt als
    /// Wartezeit: Wer weiter vorn steht, wird zuerst berücksichtigt. Die Methode ist deterministisch und ändert die Eingabe nicht.
    /// Nutzer, für die keine ausreichend passende Gruppe zustande kommt, bleiben im Pool und tauchen in keinem Vorschlag auf.
    /// </summary>
    public IReadOnlyList<GroupProposal> ProposeGroups(IReadOnlyList<CandidateProfile> pool)
    {
        var remaining = pool
            .Where(IsEligible)
            .GroupBy(c => c.UserId)
            .Select(g => g.First())
            .ToList();

        var proposals = new List<GroupProposal>();
        var withoutLuck = new HashSet<Guid>();

        while (remaining.Count >= options.MinGroupSize)
        {
            var seed = remaining.FirstOrDefault(c => !withoutLuck.Contains(c.UserId));
            if (seed is null)
            {
                break;
            }

            var proposal = BuildProposal(seed, remaining);
            if (proposal is null)
            {
                // Für diesen Nutzer reicht der Pool derzeit nicht. Er bleibt vorn in der Warteschlange,
                // blockiert aber nicht die Nutzer hinter ihm.
                withoutLuck.Add(seed.UserId);
                continue;
            }

            proposals.Add(proposal);
            var taken = proposal.MemberIds.ToHashSet();
            remaining.RemoveAll(c => taken.Contains(c.UserId));
        }

        return proposals;
    }

    private GroupProposal? BuildProposal(CandidateProfile seed, IReadOnlyList<CandidateProfile> remaining)
    {
        var target = Math.Max(options.MinGroupSize, TargetSizeFor(seed.GroupSize));
        var members = new List<CandidateProfile> { seed };

        while (members.Count < target)
        {
            var provisional = new GroupProfile(Guid.Empty, target, members);
            var best = remaining
                .Where(c => members.All(m => m.UserId != c.UserId && !m.ConflictsWith(c)))
                .Select(c => (Candidate: c, Score: Rate(c, provisional).Value))
                .Where(x => x.Score >= options.MinAssignmentScore)
                .OrderByDescending(x => x.Score)
                .Select(x => ((CandidateProfile Candidate, double Score)?)x)
                .FirstOrDefault();
            if (best is null)
            {
                break;
            }

            members.Add(best.Value.Candidate);
        }

        if (members.Count < options.MinGroupSize)
        {
            return null;
        }

        var finalTarget = Math.Max(options.MinGroupSize, (int)Math.Round(members.Average(m => TargetSizeFor(m.GroupSize))));
        var group = new GroupProfile(Guid.Empty, finalTarget, members);
        var assessment = Assess(group);
        if (assessment.Cohesion < options.MinGroupCohesion)
        {
            return null;
        }

        var scores = members.ToDictionary(m => m.UserId, m => Rate(m, WithoutMember(group, m)));
        var frequency = Affinity.Frequency(members.Select(m => m.InterestIds), members.Count);
        var dominantCategory = frequency
            .Select(pair => (Category: catalog.CategoryOf(pair.Key), Weight: pair.Value))
            .Where(x => x.Category is not null)
            .GroupBy(x => x.Category!.Value)
            .OrderByDescending(g => g.Sum(x => x.Weight))
            .ThenBy(g => g.Key)
            .Select(g => (int?)g.Key)
            .FirstOrDefault();

        return new GroupProposal(
            members.Select(m => m.UserId).ToList(),
            seed.Mode,
            finalTarget,
            assessment.SharedInterestIds.Take(3).ToList(),
            dominantCategory,
            assessment,
            scores);
    }

    private int TargetSizeFor(GroupSizePreference preference) => preference switch
    {
        GroupSizePreference.Small => options.SmallTargetSize,
        GroupSizePreference.Large => options.LargeTargetSize,
        _ => options.MediumTargetSize,
    };

    private static GroupProfile WithoutMember(GroupProfile group, CandidateProfile member) =>
        group with { Members = group.Members.Where(m => m.UserId != member.UserId).ToList() };
}
