namespace Messenger.Domain.Matching.Engine;

/// <summary>
/// Regelbasierte Matching-Engine (Prompt 4.2). Sie kennt weder Datenbank noch Uhrzeit und liefert bei gleicher Eingabe
/// immer dasselbe Ergebnis. Dadurch lässt sie sich mit Testprofilen und Gruppenkonstellationen gründlich prüfen.
/// Für das MVP ist bewusst kein Machine Learning im Spiel (Prompt 4.5).
/// </summary>
public sealed partial class MatchingEngine(MatchingOptions options, MatchingCatalog catalog)
{
    /// <summary>
    /// Bewertet einen Nutzer gegen eine Gruppe, ohne Ausschlussregeln oder Mindestwerte anzuwenden.
    /// Maßgeblich ist der Modus des Nutzers: Er bestimmt, wie er zugeordnet werden möchte.
    /// </summary>
    public MatchScore Rate(CandidateProfile candidate, GroupProfile group)
    {
        var members = group.Members;
        if (members.Count == 0)
        {
            return new MatchScore(0, [], new Dictionary<string, double>());
        }

        var interestWeights = Affinity.Frequency(members.Select(m => m.InterestIds), members.Count);
        var goalWeights = Affinity.Frequency(members.Select(m => m.GoalIds), members.Count);

        var interests = Affinity.Overlap(candidate.InterestIds, interestWeights, options.InterestNormalizationCap);
        // Ziele sind optional. Hat der Nutzer keine oder die Gruppe keine, entfällt das Kriterium, statt zu bestrafen.
        var goals = goalWeights.Count == 0
            ? null
            : Affinity.Overlap(candidate.GoalIds, goalWeights, options.InterestNormalizationCap);
        var times = ActivityTimesScore(candidate, members);
        var size = GroupSizeScore(candidate, group);
        var intensity = IntensityScore(candidate, members);
        var diversity = DiversityScore(candidate, members, interests, goals, interestWeights, out var diversityItems);

        var components = new Dictionary<string, double>();
        void Add(string name, double? value)
        {
            if (value is { } v)
            {
                components[name] = v;
            }
        }

        Add(ScoreComponent.Interests, interests);
        Add(ScoreComponent.Goals, goals);
        Add(ScoreComponent.ActivityTimes, times);
        Add(ScoreComponent.GroupSize, size);
        Add(ScoreComponent.Intensity, intensity);
        Add(ScoreComponent.Diversity, diversity);

        var value = Combine(candidate, components);
        var reasons = BuildReasons(candidate, interestWeights, goalWeights, components, diversityItems, group);
        return new MatchScore(value, reasons, components);
    }

    /// <summary>
    /// Wie <see cref="Rate"/>, wendet aber die Regeln für echte Zuordnungen an. Liefert <c>null</c>, wenn der Nutzer
    /// dieser Gruppe nicht zugeordnet werden darf oder die Passung zu gering ist.
    /// </summary>
    public MatchScore? Match(CandidateProfile candidate, GroupProfile group)
    {
        if (!IsEligible(candidate))
        {
            return null;
        }

        // Eine verlassene Gruppe wird nie erneut zugeordnet (Prompt 2.5).
        if (candidate.LeftGroupIds?.Contains(group.GroupId) == true)
        {
            return null;
        }

        if (group.Members.Count == 0 || group.Members.Any(m => m.UserId == candidate.UserId))
        {
            return null;
        }

        // Wer jemanden in der Gruppe blockiert hat oder von ihm blockiert wurde, kommt nicht hinein (ADR-004).
        if (group.Members.Any(candidate.ConflictsWith))
        {
            return null;
        }

        if (group.Members.Count >= Math.Ceiling(group.TargetSize * options.MaxMemberFactor))
        {
            return null;
        }

        var score = Rate(candidate, group);
        return score.Value >= options.MinAssignmentScore ? score : null;
    }

    /// <summary>Alle Gruppen, denen der Nutzer zugeordnet werden dürfte, beste zuerst.</summary>
    public IReadOnlyList<(GroupProfile Group, MatchScore Score)> RankGroups(
        CandidateProfile candidate, IEnumerable<GroupProfile> groups) =>
        groups
            .Select(group => (Group: group, Score: Match(candidate, group)))
            .Where(x => x.Score is not null)
            .Select(x => (x.Group, Score: x.Score!))
            .OrderByDescending(x => x.Score.Value)
            .ThenBy(x => x.Group.GroupId)
            .ToList();

    /// <summary>Ob eine Gruppe mit so vielen aktiven Mitgliedern zu klein ist und zuerst aufgefüllt werden soll.</summary>
    public bool IsUnderstaffed(int activeMembers) => activeMembers < options.MinActiveMembers;

    /// <summary>Nutzer dürfen nur zugeordnet werden, wenn sie es erlauben und genug Interessen angegeben haben.</summary>
    public bool IsEligible(CandidateProfile candidate) =>
        candidate.AllowAssignments && candidate.InterestIds.Count >= options.MinInterests;

    // --- Einzelne Kriterien ------------------------------------------------------------------------------------

    private static double? ActivityTimesScore(CandidateProfile candidate, IReadOnlyList<CandidateProfile> members)
    {
        var wanted = Affinity.Flags(candidate.ActivityTimes).ToList();
        if (wanted.Count == 0)
        {
            return null;
        }

        var withTimes = members.Where(m => m.ActivityTimes != ActivityTimes.None).ToList();
        if (withTimes.Count == 0)
        {
            return null;
        }

        // Eine Zeit „passt“, wenn mindestens die Hälfte der Mitglieder mit Angabe sie ebenfalls nennt.
        var needed = Math.Ceiling(withTimes.Count * 0.5);
        var covered = wanted.Count(flag => withTimes.Count(m => m.ActivityTimes.HasFlag(flag)) >= needed);
        return (double)covered / wanted.Count;
    }

    private double GroupSizeScore(CandidateProfile candidate, GroupProfile group) =>
        Affinity.StepSimilarity((int)candidate.GroupSize, (int)SizeCategory(group.TargetSize));

    private GroupSizePreference SizeCategory(int size) =>
        size <= options.SmallGroupMax ? GroupSizePreference.Small
        : size <= options.MediumGroupMax ? GroupSizePreference.Medium
        : GroupSizePreference.Large;

    private static double? IntensityScore(CandidateProfile candidate, IReadOnlyList<CandidateProfile> members)
    {
        if (members.Count == 0)
        {
            return null;
        }

        var ordered = members.Select(m => (int)m.Intensity).Order().ToList();
        var median = ordered[ordered.Count / 2];
        return Affinity.StepSimilarity((int)candidate.Intensity, median);
    }

    /// <summary>
    /// Vielfalt gibt es nur in den Modi „Ergänzend“ und „Entdeckung“. Beide brauchen eine gemeinsame Basis, sonst
    /// wäre es Zufall statt Matching (Prompt 4.1: „ausreichend gemeinsame Anknüpfungspunkte“).
    /// </summary>
    private double? DiversityScore(
        CandidateProfile candidate,
        IReadOnlyList<CandidateProfile> members,
        double? interests,
        double? goals,
        IReadOnlyDictionary<int, double> interestWeights,
        out IReadOnlyList<string> items)
    {
        items = [];
        if (candidate.Mode is not (MatchingMode.Complementary or MatchingMode.Discovery))
        {
            return null;
        }

        var basis = Math.Max(interests ?? 0, goals ?? 0);
        if (basis < options.MinSharedBase)
        {
            return 0;
        }

        // „Ergänzend“ fragt: Was bringt der Nutzer mit, das der Gruppe fehlt? „Entdeckung“ fragt umgekehrt:
        // Was findet der Nutzer in der Gruppe, das er noch nicht kennt?
        if (candidate.Mode == MatchingMode.Complementary)
        {
            var fresh = candidate.InterestIds
                .Where(id => !interestWeights.ContainsKey(id))
                .Order()
                .ToList();
            items = fresh.Take(3).Select(catalog.InterestName).ToList();
            return candidate.InterestIds.Count == 0 ? 0 : (double)fresh.Count / candidate.InterestIds.Count;
        }

        var groupInterests = interestWeights.Keys.ToList();
        if (groupInterests.Count == 0)
        {
            return 0;
        }

        var novel = groupInterests
            .Where(id => !candidate.InterestIds.Contains(id))
            .OrderByDescending(id => interestWeights[id])
            .ThenBy(id => id)
            .ToList();
        items = novel.Take(3).Select(catalog.InterestName).ToList();
        return (double)novel.Count / groupInterests.Count;
    }

    /// <summary>
    /// Gewichtetes Mittel der vorhandenen Kriterien. Fehlende Angaben werden nicht als 0 gewertet, ihr Gewicht
    /// verteilt sich auf die übrigen. Die Offenheit skaliert nur das Gewicht der Vielfalt.
    /// </summary>
    private double Combine(CandidateProfile candidate, IReadOnlyDictionary<string, double> components)
    {
        var weights = options.Weights.GetValueOrDefault(candidate.Mode) ?? options.Weights[MatchingMode.Combined];
        var opennessFactor = options.OpennessFactors.GetValueOrDefault(candidate.Openness, 1.0);

        var weighted = new (string Name, double Weight)[]
        {
            (ScoreComponent.Interests, weights.Interests),
            (ScoreComponent.Goals, weights.Goals),
            (ScoreComponent.ActivityTimes, weights.ActivityTimes),
            (ScoreComponent.GroupSize, weights.GroupSize),
            (ScoreComponent.Intensity, weights.Intensity),
            (ScoreComponent.Diversity, weights.Diversity * opennessFactor),
        };

        double total = 0, sum = 0;
        foreach (var (name, weight) in weighted)
        {
            if (weight <= 0 || !components.TryGetValue(name, out var value))
            {
                continue;
            }

            total += weight * value;
            sum += weight;
        }

        return sum == 0 ? 0 : Math.Clamp(total / sum, 0, 1);
    }

    private IReadOnlyList<MatchReason> BuildReasons(
        CandidateProfile candidate,
        IReadOnlyDictionary<int, double> interestWeights,
        IReadOnlyDictionary<int, double> goalWeights,
        IReadOnlyDictionary<string, double> components,
        IReadOnlyList<string> diversityItems,
        GroupProfile group)
    {
        var reasons = new List<MatchReason>();

        var sharedInterests = Affinity.Shared(candidate.InterestIds, interestWeights, options.SharedThreshold);
        if (sharedInterests.Count > 0)
        {
            reasons.Add(new MatchReason(MatchReasonCodes.SharedInterests, sharedInterests.Select(catalog.InterestName).ToList()));
        }

        var sharedGoals = Affinity.Shared(candidate.GoalIds, goalWeights, options.SharedThreshold);
        if (sharedGoals.Count > 0)
        {
            reasons.Add(new MatchReason(MatchReasonCodes.SharedGoals, sharedGoals.Select(catalog.GoalName).ToList()));
        }

        if (diversityItems.Count > 0)
        {
            var code = candidate.Mode == MatchingMode.Complementary
                ? MatchReasonCodes.ComplementaryInterests
                : MatchReasonCodes.NewPerspectives;
            reasons.Add(new MatchReason(code, diversityItems));
        }

        if (components.TryGetValue(ScoreComponent.ActivityTimes, out var times) && times >= 0.5)
        {
            var overlap = Affinity.Flags(candidate.ActivityTimes)
                .Where(flag => group.Members.Count(m => m.ActivityTimes.HasFlag(flag)) * 2 >= group.Members.Count(m => m.ActivityTimes != ActivityTimes.None))
                .Select(flag => flag.ToString())
                .ToList();
            if (overlap.Count > 0)
            {
                reasons.Add(new MatchReason(MatchReasonCodes.SimilarActivityTimes, overlap));
            }
        }

        if (components.TryGetValue(ScoreComponent.GroupSize, out var size) && size >= 1.0)
        {
            reasons.Add(new MatchReason(MatchReasonCodes.GroupSizeFit, [SizeCategory(group.TargetSize).ToString()]));
        }

        return reasons;
    }
}
