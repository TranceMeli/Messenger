namespace Messenger.Domain.Matching.Engine;

/// <summary>Eine bestehende Gruppe aus Sicht der Engine: ihre aktiven Mitglieder und der Größenrichtwert.</summary>
public sealed record GroupProfile(Guid GroupId, int TargetSize, IReadOnlyList<CandidateProfile> Members);
