using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Matching;

public class MatchingEngineMatchTests
{
    private readonly MatchingEngine _engine = Engine();
    private static readonly int[] Creative = [Zeichnen, Musik, Fotografie];
    private static readonly int[] Gamer = [Gaming, Filme, Buecher];

    private static GroupProfile CreativeGroup(int members = 4, int target = 8) =>
        Group(target, Clones(1, members, Creative));

    [Fact]
    public void A_fitting_candidate_is_matched_with_reasons()
    {
        var score = _engine.Match(Person(10, Creative), CreativeGroup());

        Assert.NotNull(score);
        Assert.True(score!.Value > 0.9);
        Assert.NotEmpty(score.Reasons);
    }

    [Fact]
    public void A_candidate_who_paused_assignments_is_never_matched()
    {
        Assert.Null(_engine.Match(Person(10, Creative, allow: false), CreativeGroup()));
    }

    [Fact]
    public void A_group_the_candidate_left_is_never_assigned_again()
    {
        var group = CreativeGroup();

        var left = _engine.Match(Person(10, Creative, left: [group.GroupId]), group);
        var otherGroupLeft = _engine.Match(Person(11, Creative, left: [Guid.NewGuid()]), group);

        Assert.Null(left);
        Assert.NotNull(otherGroupLeft);
    }

    [Fact]
    public void Candidates_with_fewer_than_the_minimum_interests_are_not_matched()
    {
        Assert.Null(_engine.Match(Person(10, [Zeichnen, Musik]), CreativeGroup()));
        Assert.NotNull(_engine.Match(Person(11, [Zeichnen, Musik, Fotografie]), CreativeGroup()));
    }

    [Fact]
    public void Existing_members_are_not_matched_to_their_own_group()
    {
        var group = CreativeGroup();

        Assert.Null(_engine.Match(group.Members[0], group));
    }

    [Fact]
    public void An_empty_group_cannot_receive_members()
    {
        Assert.Null(_engine.Match(Person(10, Creative), Group()));
    }

    [Fact]
    public void A_group_accepts_members_up_to_one_and_a_half_times_its_target_size()
    {
        // Richtwert 4, Faktor 1,5: höchstens 6 Mitglieder.
        Assert.NotNull(_engine.Match(Person(20, Creative), CreativeGroup(members: 5, target: 4)));
        Assert.Null(_engine.Match(Person(21, Creative), CreativeGroup(members: 6, target: 4)));
    }

    [Fact]
    public void Weak_matches_below_the_minimum_score_are_rejected()
    {
        // Keine Überschneidung: nur Größe und Intensität passen, das ergibt 0,25 und liegt unter 0,35.
        var score = _engine.Match(Person(10, Gamer), CreativeGroup());

        Assert.Null(score);
    }

    [Fact]
    public void The_minimum_score_can_be_configured()
    {
        var lenient = Engine(o => o.MinAssignmentScore = 0.1);

        Assert.NotNull(lenient.Match(Person(10, Gamer), CreativeGroup()));
    }

    [Fact]
    public void Eligibility_requires_permission_and_enough_interests()
    {
        Assert.True(_engine.IsEligible(Person(1, Creative)));
        Assert.False(_engine.IsEligible(Person(2, Creative, allow: false)));
        Assert.False(_engine.IsEligible(Person(3, [Zeichnen])));
    }

    [Fact]
    public void Groups_are_ranked_best_first_and_unsuitable_ones_are_left_out()
    {
        var creative = Group(8, Clones(1, 4, Creative)) with { GroupId = Id(901) };
        var mixed = Group(8, Clones(5, 4, [Zeichnen, Gaming, Sport])) with { GroupId = Id(902) };
        var gamers = Group(8, Clones(9, 4, Gamer)) with { GroupId = Id(903) };

        var ranking = _engine.RankGroups(Person(10, Creative), [gamers, mixed, creative]);

        Assert.Equal([Id(901), Id(902)], ranking.Select(r => r.Group.GroupId));
        Assert.True(ranking[0].Score.Value > ranking[1].Score.Value);
    }

    [Fact]
    public void Ranking_skips_groups_the_candidate_left()
    {
        var creative = Group(8, Clones(1, 4, Creative)) with { GroupId = Id(901) };
        var similar = Group(8, Clones(5, 4, [Zeichnen, Musik, Programmierung])) with { GroupId = Id(902) };

        var ranking = _engine.RankGroups(Person(10, Creative, left: [Id(901)]), [creative, similar]);

        Assert.Equal([Id(902)], ranking.Select(r => r.Group.GroupId));
    }

    [Fact]
    public void Ranking_is_stable_for_equal_scores()
    {
        var first = Group(8, Clones(1, 4, Creative)) with { GroupId = Id(902) };
        var second = Group(8, Clones(5, 4, Creative)) with { GroupId = Id(901) };

        var ranking = _engine.RankGroups(Person(10, Creative), [first, second]);

        Assert.Equal([Id(901), Id(902)], ranking.Select(r => r.Group.GroupId));
    }
}
