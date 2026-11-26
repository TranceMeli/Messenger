using Messenger.Domain.Matching;

namespace Messenger.Infrastructure.Persistence.Seeding;

/// <summary>
/// Startdaten für Interessen und Ziele (Produktkonzept, Abschnitt 3.1). Sie werden über EF-Migrationen eingespielt,
/// damit jede Umgebung denselben Katalog hat. IDs und Keys sind fest und dürfen sich nie ändern, weil Nutzerdaten darauf zeigen.
/// </summary>
public static class CatalogSeedData
{
    // Fester Zeitstempel: HasData muss bei jedem Migrationslauf identische Werte liefern.
    private static readonly DateTime SeededAt = new(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);

    public static IReadOnlyList<InterestCategory> Categories { get; } =
    [
        new() { Id = 1, Key = "kreativ", Name = "Kreativ", SortOrder = 1 },
        new() { Id = 2, Key = "technik-wissen", Name = "Technik & Wissen", SortOrder = 2 },
        new() { Id = 3, Key = "freizeit", Name = "Freizeit", SortOrder = 3 },
    ];

    public static IReadOnlyList<Interest> Interests { get; } =
    [
        Create(1, 1, "zeichnen", "Zeichnen"),
        Create(2, 1, "musik", "Musik"),
        Create(3, 1, "musikproduktion", "Musikproduktion"),
        Create(4, 1, "fotografie", "Fotografie"),
        Create(5, 1, "kreative-projekte", "Kreative Projekte"),
        Create(6, 2, "programmierung", "Programmierung"),
        Create(7, 2, "technologie", "Technologie"),
        Create(8, 2, "wissenschaft", "Wissenschaft"),
        Create(9, 2, "gesellschaft", "Gesellschaft"),
        Create(10, 3, "gaming", "Gaming"),
        Create(11, 3, "filme-und-serien", "Filme und Serien"),
        Create(12, 3, "buecher", "Bücher"),
        Create(13, 3, "sport", "Sport"),
        Create(14, 3, "kochen", "Kochen"),
        Create(15, 3, "reisen", "Reisen"),
    ];

    public static IReadOnlyList<ConversationGoal> Goals { get; } =
    [
        new() { Id = 1, Key = "new-people", Name = "Neue Menschen kennenlernen", Description = "Offen für neue Kontakte", SortOrder = 1 },
        new() { Id = 2, Key = "casual-chat", Name = "Ungezwungener Austausch", Description = "Locker quatschen", SortOrder = 2 },
        new() { Id = 3, Key = "shared-hobbies", Name = "Gemeinsame Hobbys", Description = "Zusammen spielen, hören, schauen", SortOrder = 3 },
        new() { Id = 4, Key = "learning", Name = "Lernen und Wissensaustausch", Description = "Voneinander lernen", SortOrder = 4 },
        new() { Id = 5, Key = "shared-projects", Name = "Gemeinsame Projekte", Description = "Etwas zusammen bauen oder gestalten", SortOrder = 5 },
        new() { Id = 6, Key = "leisure-activities", Name = "Freizeitaktivitäten", Description = "Gemeinsam etwas unternehmen", SortOrder = 6 },
        new() { Id = 7, Key = "discussions", Name = "Diskussionen und unterschiedliche Perspektiven", Description = "Meinungen austauschen", SortOrder = 7 },
        new() { Id = 8, Key = "creative-collaboration", Name = "Kreative Zusammenarbeit", Description = "Gemeinsam kreativ arbeiten", SortOrder = 8 },
    ];

    private static Interest Create(int id, int categoryId, string key, string name) => new()
    {
        Id = id,
        CategoryId = categoryId,
        Key = key,
        Name = name,
        Status = InterestStatus.Approved,
        CreatedAt = SeededAt,
    };
}
