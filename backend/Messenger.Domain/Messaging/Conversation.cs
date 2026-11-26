namespace Messenger.Domain.Messaging;

public enum ConversationType
{
    /// <summary>Der Chat einer Gruppe. Genau einer pro Gruppe, die Mitglieder ergeben sich aus der Gruppe.</summary>
    Group = 0,

    /// <summary>Private Unterhaltung zwischen zwei Personen, die eine Gruppe teilen.</summary>
    Direct = 1,
}

/// <summary>
/// Eine Unterhaltung. Gruppenchats hängen über <see cref="GroupId"/> an ihrer Gruppe und haben keine eigene
/// Mitgliederliste: Wer aktives Gruppenmitglied ist, darf mitlesen und schreiben. Private Unterhaltungen nennen
/// ihre beiden Personen, sortiert, damit ein Paar nur eine Unterhaltung hat.
/// </summary>
public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ConversationType Type { get; set; }

    /// <summary>Nur bei Gruppenchats.</summary>
    public Guid? GroupId { get; set; }

    /// <summary>Nur bei privaten Unterhaltungen. Immer die kleinere der beiden IDs (siehe <see cref="Direct"/>).</summary>
    public Guid? UserAId { get; set; }

    /// <summary>Nur bei privaten Unterhaltungen. Immer die größere der beiden IDs.</summary>
    public Guid? UserBId { get; set; }

    /// <summary>
    /// Wer die private Unterhaltung eröffnet hat. Bis zur ersten Nachricht sieht nur diese Person sie in ihrer Liste,
    /// damit niemand durch bloßes Anklicken einen leeren Chat in die Liste eines anderen legt. <c>null</c>: für beide sichtbar.
    /// </summary>
    public Guid? InitiatorId { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastMessageAt { get; set; }

    /// <summary>
    /// Nummer der letzten Nachricht. Jede Nachricht bekommt die nächste Nummer. Clients laden damit gezielt nach
    /// („alles nach Nummer n“), und die Reihenfolge ist unabhängig von Uhren.
    /// </summary>
    public long LastSeq { get; set; }

    public static Conversation ForGroup(Guid groupId, DateTime now) =>
        new() { Type = ConversationType.Group, GroupId = groupId, CreatedAt = now };

    public static Conversation Direct(Guid first, Guid second, DateTime now, Guid? initiator = null)
    {
        var (a, b) = Sorted(first, second);
        return new Conversation { Type = ConversationType.Direct, UserAId = a, UserBId = b, InitiatorId = initiator, CreatedAt = now };
    }

    /// <summary>
    /// Sortiert ein Paar so, wie die Datenbank es vergleicht (Text, Zeichen für Zeichen). Die Sortierung von
    /// <see cref="Guid.CompareTo(Guid)"/> weicht davon ab und würde die Prüfung <c>UserAId &lt; UserBId</c> verletzen.
    /// </summary>
    public static (Guid A, Guid B) Sorted(Guid first, Guid second) =>
        string.CompareOrdinal(first.ToString().ToUpperInvariant(), second.ToString().ToUpperInvariant()) <= 0
            ? (first, second)
            : (second, first);

    public bool Includes(Guid userId) => UserAId == userId || UserBId == userId;

    public Guid? OtherUser(Guid userId) =>
        UserAId == userId ? UserBId : UserBId == userId ? UserAId : null;
}
