using Messenger.Domain.Matching.Engine;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Matching;

/// <summary>Blockaden (ADR-004): Zwei Menschen, von denen einer den anderen blockiert hat, landen nie in einer Gruppe.</summary>
public class BlockingEngineTests
{
    private readonly MatchingEngine _engine = Engine();
    private static readonly int[] Creative = [Zeichnen, Musik, Fotografie];

    private static CandidateProfile Creator(int number, params Guid[] blocked) => Person(number, Creative, blocked: blocked);

    [Fact]
    public void Someone_is_not_assigned_to_a_group_with_a_person_they_blocked()
    {
        var group = Group(Creator(1), Creator(2), Creator(3));

        var score = _engine.Match(Creator(4, Id(2)), group);

        Assert.Null(score);
    }

    [Fact]
    public void Someone_is_not_assigned_to_a_group_with_a_person_who_blocked_them()
    {
        // Die Blockade steht nur im Profil des Blockierenden. Es muss trotzdem in beide Richtungen wirken.
        var group = Group(Creator(1), Creator(2, Id(4)), Creator(3));

        Assert.Null(_engine.Match(Creator(4), group));
    }

    [Fact]
    public void Without_a_block_the_same_person_fits_the_group()
    {
        var group = Group(Creator(1), Creator(2), Creator(3));

        Assert.NotNull(_engine.Match(Creator(4), group));
    }

    [Fact]
    public void A_blocked_pair_is_never_proposed_for_the_same_new_group()
    {
        var pool = new[] { Creator(1, Id(2)), Creator(2), Creator(3), Creator(4), Creator(5), Creator(6) };

        var proposals = _engine.ProposeGroups(pool);

        Assert.NotEmpty(proposals);
        Assert.All(proposals, p => Assert.False(p.MemberIds.Contains(Id(1)) && p.MemberIds.Contains(Id(2))));
    }

    [Fact]
    public void If_the_pool_only_works_with_a_blocked_pair_no_group_is_formed()
    {
        // Genau vier Personen, zwei davon blockiert: Es gibt keine erlaubte Vierergruppe.
        var pool = new[] { Creator(1, Id(2)), Creator(2), Creator(3), Creator(4) };

        Assert.Empty(_engine.ProposeGroups(pool));
    }

    [Fact]
    public void A_block_in_the_reverse_direction_also_prevents_a_new_group()
    {
        var pool = new[] { Creator(1), Creator(2, Id(1)), Creator(3), Creator(4) };

        Assert.Empty(_engine.ProposeGroups(pool));
    }

    [Fact]
    public void Blocks_between_unrelated_people_change_nothing()
    {
        var pool = new[] { Creator(1, Id(99)), Creator(2), Creator(3), Creator(4) };

        Assert.Single(_engine.ProposeGroups(pool));
    }

    [Fact]
    public void ConflictsWith_works_in_both_directions()
    {
        var a = Creator(1, Id(2));
        var b = Creator(2);

        Assert.True(a.ConflictsWith(b));
        Assert.True(b.ConflictsWith(a));
        Assert.False(a.ConflictsWith(Creator(3)));
    }
}
