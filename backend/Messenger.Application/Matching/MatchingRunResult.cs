namespace Messenger.Application.Matching;

/// <summary>Ergebnis eines Matching-Laufs. Enthält nur Zähler, keine personenbezogenen Daten (sicher für Logs).</summary>
/// <param name="AssignedToExistingGroups">Nutzer, die einer bestehenden Gruppe zugeordnet wurden.</param>
/// <param name="GroupsCreated">Neu angelegte Gruppen.</param>
/// <param name="UsersInNewGroups">Nutzer, die in neue Gruppen kamen.</param>
/// <param name="UsersStillWaiting">Nutzer, die nach dem Lauf weiter auf eine Gruppe warten.</param>
public sealed record MatchingRunResult(
    int AssignedToExistingGroups,
    int GroupsCreated,
    int UsersInNewGroups,
    int UsersStillWaiting)
{
    public int TotalAssigned => AssignedToExistingGroups + UsersInNewGroups;
}
