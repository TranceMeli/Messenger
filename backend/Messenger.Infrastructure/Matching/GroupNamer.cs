using Messenger.Domain.Groups;

namespace Messenger.Infrastructure.Matching;

/// <summary>Erzeugt Namen für automatisch gebildete Gruppen (ADR-003). Admins können sie später umbenennen.</summary>
internal static class GroupNamer
{
    /// <param name="sharedInterestNames">Die stärksten gemeinsamen Interessen, wichtigstes zuerst.</param>
    /// <param name="categoryName">Themenbereich als Rückfall, wenn es kein gemeinsames Interesse gibt.</param>
    /// <param name="takenNames">Bereits vergebene Namen. Doppelte bekommen eine Nummer.</param>
    public static string NameFor(IReadOnlyList<string> sharedInterestNames, string? categoryName, ISet<string> takenNames)
    {
        var baseName = sharedInterestNames.Count switch
        {
            >= 2 => $"{sharedInterestNames[0]} & {sharedInterestNames[1]}",
            1 => $"Rund um {sharedInterestNames[0]}",
            _ => categoryName is null ? "Neue Gruppe" : $"{categoryName}-Runde",
        };

        if (baseName.Length > Group.NameMaxLength)
        {
            baseName = baseName[..Group.NameMaxLength];
        }

        var name = baseName;
        for (var number = 2; takenNames.Contains(name); number++)
        {
            var suffix = $" {number}";
            name = baseName[..Math.Min(baseName.Length, Group.NameMaxLength - suffix.Length)] + suffix;
        }

        takenNames.Add(name);
        return name;
    }
}
