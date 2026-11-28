namespace Messenger.Domain.Messaging;

/// <summary>
/// Persönlicher Stand eines Nutzers in einer Unterhaltung: bis wohin zugestellt und gelesen. Statt einer Zeile pro
/// Nachricht genügen zwei Zeiger, weil Nachrichten in Reihenfolge ihrer Nummer gelesen werden. Die Zeile entsteht bei
/// Bedarf. Sie gibt kein Recht: Zugriff folgt immer aus Gruppe oder Paar (siehe Rechteprüfer).
/// </summary>
public class ConversationMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Alles bis zu dieser Nummer ist auf mindestens einem Gerät des Nutzers angekommen.</summary>
    public long LastDeliveredSeq { get; set; }

    /// <summary>Alles bis zu dieser Nummer hat der Nutzer gelesen.</summary>
    public long LastReadSeq { get; set; }

    /// <summary>
    /// Bis wohin andere sehen, dass der Nutzer gelesen hat. Folgt <see cref="LastReadSeq"/>, solange der Nutzer
    /// Lesebestätigungen sendet, und bleibt stehen, solange er sie abgeschaltet hat. So bleiben bereits gesendete
    /// Bestätigungen bestehen, und neue entstehen nicht. Der eigene Ungelesen-Zähler nutzt immer <see cref="LastReadSeq"/>.
    /// </summary>
    public long LastReadSharedSeq { get; set; }

    /// <summary>Nur für private Unterhaltungen. Gruppenchats nutzen <c>GroupMember.IsMuted</c>.</summary>
    public bool IsMuted { get; set; }

    public const int MaxPinned = 3;

    /// <summary>
    /// Der Nutzer hat die Unterhaltung ins Archiv gelegt. Nur seine Ansicht ändert sich, den anderen bleibt sie in der Liste.
    /// Eine neue Nachricht holt sie zurück, außer sie ist stummgeschaltet.
    /// </summary>
    public bool IsArchived { get; set; }

    /// <summary>Wann der Nutzer die Unterhaltung angeheftet hat. <c>null</c>, wenn nicht. Angeheftete stehen oben, die ältere Anheftung zuerst.</summary>
    public DateTime? PinnedAt { get; set; }

    public Conversation? Conversation { get; set; }
}
