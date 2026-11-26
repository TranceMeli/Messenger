namespace Messenger.Application.Matching;

/// <summary>Merkt sich, wann der Matching-Job zuletzt gelaufen ist, damit die Oberfläche „zuletzt geprüft“ anzeigen kann.</summary>
public interface IMatchingRunState
{
    DateTime? LastRunAt { get; }
    void Record(DateTime finishedAtUtc);
}
