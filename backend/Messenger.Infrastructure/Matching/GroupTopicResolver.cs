using Messenger.Domain.Groups;

namespace Messenger.Infrastructure.Matching;

/// <summary>Leitet die Themenfarbe einer neuen Gruppe aus ihren Interessen ab (Design System, Abschnitt 8).</summary>
internal static class GroupTopicResolver
{
    // Einzelne Interessen, die eine eigene Themenfarbe haben, gehen den Kategorien vor.
    private static readonly Dictionary<string, GroupTopic> ByInterest = new()
    {
        ["gaming"] = GroupTopic.Gaming,
        ["sport"] = GroupTopic.Sport,
    };

    private static readonly Dictionary<string, GroupTopic> ByCategory = new()
    {
        ["kreativ"] = GroupTopic.Creativity,
        ["technik-wissen"] = GroupTopic.Technology,
        ["freizeit"] = GroupTopic.Leisure,
    };

    public static GroupTopic Resolve(
        int? dominantCategoryId,
        IReadOnlyList<int> sharedInterestIds,
        IReadOnlyDictionary<int, string> interestKeys,
        IReadOnlyDictionary<int, string> categoryKeys)
    {
        if (sharedInterestIds.Count > 0
            && interestKeys.TryGetValue(sharedInterestIds[0], out var interestKey)
            && ByInterest.TryGetValue(interestKey, out var byInterest))
        {
            return byInterest;
        }

        if (dominantCategoryId is { } category
            && categoryKeys.TryGetValue(category, out var categoryKey)
            && ByCategory.TryGetValue(categoryKey, out var byCategory))
        {
            return byCategory;
        }

        return GroupTopic.General;
    }
}
