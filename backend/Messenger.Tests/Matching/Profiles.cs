using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using Messenger.Infrastructure.Persistence.Seeding;

namespace Messenger.Tests.Matching;

/// <summary>Bausteine für Testprofile. Verwendet den echten Katalog aus den Startdaten, damit IDs und Kategorien stimmen.</summary>
internal static class Profiles
{
    // Interessen (Kategorie 1: Kreativ)
    public const int Zeichnen = 1, Musik = 2, Musikproduktion = 3, Fotografie = 4, KreativeProjekte = 5;

    // Kategorie 2: Technik und Wissen
    public const int Programmierung = 6, Technologie = 7, Wissenschaft = 8, Gesellschaft = 9;

    // Kategorie 3: Freizeit
    public const int Gaming = 10, Filme = 11, Buecher = 12, Sport = 13, Kochen = 14, Reisen = 15;

    // Ziele
    public const int GoalNewPeople = 1, GoalCasual = 2, GoalHobbies = 3, GoalLearning = 4, GoalProjects = 5;

    public static readonly MatchingCatalog Catalog = new(
        CatalogSeedData.Interests.ToDictionary(i => i.Id, i => i.Name),
        CatalogSeedData.Interests.ToDictionary(i => i.Id, i => i.CategoryId),
        CatalogSeedData.Categories.ToDictionary(c => c.Id, c => c.Name),
        CatalogSeedData.Goals.ToDictionary(g => g.Id, g => g.Name));

    public static Guid Id(int number) => new(number, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);

    public static CandidateProfile Person(
        int number,
        int[] interests,
        int[]? goals = null,
        MatchingMode mode = MatchingMode.Combined,
        GroupSizePreference size = GroupSizePreference.Medium,
        OpennessLevel openness = OpennessLevel.Medium,
        ConversationIntensity intensity = ConversationIntensity.Normal,
        ActivityTimes times = ActivityTimes.None,
        bool allow = true,
        Guid[]? left = null,
        Guid[]? blocked = null) =>
        new(
            Id(number),
            interests.ToHashSet(),
            (goals ?? []).ToHashSet(),
            mode,
            size,
            openness,
            intensity,
            times,
            allow,
            left?.ToHashSet(),
            blocked?.ToHashSet());

    /// <summary>Gruppe mit der angegebenen Zielgröße. Standard 8 entspricht „mittel“, damit die Größe nicht stört.</summary>
    public static GroupProfile Group(int target, params CandidateProfile[] members) =>
        new(Guid.Parse("00000000-0000-0000-0000-0000000000aa"), target, members);

    public static GroupProfile Group(params CandidateProfile[] members) => Group(8, members);

    public static MatchingEngine Engine(Action<MatchingOptions>? configure = null)
    {
        var options = new MatchingOptions();
        configure?.Invoke(options);
        return new MatchingEngine(options, Catalog);
    }

    /// <summary>Mehrere gleiche Personen, beginnend bei der angegebenen Nummer.</summary>
    public static CandidateProfile[] Clones(int firstNumber, int count, int[] interests, int[]? goals = null,
        GroupSizePreference size = GroupSizePreference.Medium) =>
        Enumerable.Range(firstNumber, count).Select(n => Person(n, interests, goals, size: size)).ToArray();
}
