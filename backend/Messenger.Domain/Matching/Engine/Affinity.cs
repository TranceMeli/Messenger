namespace Messenger.Domain.Matching.Engine;

/// <summary>Rechenhilfen für Überschneidungen. Alles reine Funktionen ohne Zustand.</summary>
internal static class Affinity
{
    /// <summary>Anteil der Mitglieder, die das jeweilige Element (Interesse oder Ziel) haben.</summary>
    public static Dictionary<int, double> Frequency(IEnumerable<IReadOnlySet<int>> sets, int memberCount)
    {
        var result = new Dictionary<int, double>();
        if (memberCount == 0)
        {
            return result;
        }

        foreach (var set in sets)
        {
            foreach (var id in set)
            {
                result[id] = result.GetValueOrDefault(id) + 1.0 / memberCount;
            }
        }

        return result;
    }

    /// <summary>
    /// Wie stark die Auswahl des Kandidaten von der Gruppe geteilt wird (0 bis 1). Wird nur auf die ersten
    /// <paramref name="cap"/> Elemente bezogen, damit große Auswahlen nicht benachteiligt werden.
    /// <c>null</c>, wenn der Kandidat nichts gewählt hat.
    /// </summary>
    public static double? Overlap(IReadOnlySet<int> candidate, IReadOnlyDictionary<int, double> weights, int cap)
    {
        if (candidate.Count == 0)
        {
            return null;
        }

        var sum = candidate.Sum(id => weights.GetValueOrDefault(id));
        return Math.Min(1.0, sum / Math.Min(candidate.Count, Math.Max(1, cap)));
    }

    /// <summary>Elemente des Kandidaten, die mindestens <paramref name="threshold"/> der Gruppe teilt. Stärkste zuerst.</summary>
    public static IReadOnlyList<int> Shared(
        IReadOnlySet<int> candidate, IReadOnlyDictionary<int, double> weights, double threshold) =>
        candidate
            .Where(id => weights.GetValueOrDefault(id) >= threshold && weights.GetValueOrDefault(id) > 0)
            .OrderByDescending(id => weights[id])
            .ThenBy(id => id)
            .ToList();

    /// <summary>Abstand zweier Stufen (0, 1 oder 2) als Passung: gleich 1, benachbart 0,5, gegensätzlich 0.</summary>
    public static double StepSimilarity(int a, int b) => Math.Max(0.0, 1.0 - 0.5 * Math.Abs(a - b));

    public static IEnumerable<ActivityTimes> Flags(ActivityTimes times) =>
        Enum.GetValues<ActivityTimes>().Where(flag => flag != ActivityTimes.None && times.HasFlag(flag));
}
