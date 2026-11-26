using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Matching;

public class GroupAssessmentTests
{
    private readonly MatchingEngine _engine = Engine();

    [Fact]
    public void A_group_of_like_minded_members_has_full_cohesion()
    {
        var assessment = _engine.Assess(Group(8, Clones(1, 4, [Zeichnen, Musik, Gaming])));

        Assert.Equal(1.0, assessment.Cohesion, 6);
    }

    [Fact]
    public void A_group_of_unrelated_members_has_low_cohesion()
    {
        var assessment = _engine.Assess(Group(8,
            Person(1, [Zeichnen, Musik, Fotografie]),
            Person(2, [Programmierung, Technologie, Wissenschaft]),
            Person(3, [Gaming, Filme, Buecher]),
            Person(4, [Sport, Kochen, Reisen])));

        Assert.True(assessment.Cohesion < new MatchingOptions().MinGroupCohesion);
    }

    [Fact]
    public void Cohesion_drops_when_one_member_does_not_fit()
    {
        var tight = _engine.Assess(Group(8, Clones(1, 4, [Zeichnen, Musik, Gaming])));
        var withOutlier = _engine.Assess(Group(8,
            Person(1, [Zeichnen, Musik, Gaming]),
            Person(2, [Zeichnen, Musik, Gaming]),
            Person(3, [Zeichnen, Musik, Gaming]),
            Person(4, [Sport, Kochen, Reisen])));

        Assert.True(withOutlier.Cohesion < tight.Cohesion);
    }

    [Fact]
    public void A_single_member_has_no_cohesion_and_an_empty_group_scores_zero()
    {
        Assert.Equal(0.0, _engine.Assess(Group(8, Person(1, [Zeichnen, Musik, Gaming]))).Cohesion);

        var empty = _engine.Assess(Group());
        Assert.Equal(0.0, empty.Overall);
        Assert.Empty(empty.SharedInterestIds);
    }

    [Theory]
    [InlineData(new[] { Zeichnen, Musik, Fotografie }, 1.0 / 3.0)]
    [InlineData(new[] { Zeichnen, Programmierung, Gaming }, 1.0)]
    public void Diversity_counts_the_topic_areas_the_group_covers(int[] interests, double expected)
    {
        var assessment = _engine.Assess(Group(8, Clones(1, 4, interests)));

        Assert.Equal(expected, assessment.Diversity, 6);
    }

    [Theory]
    [InlineData(4, 4, 1.0)]
    [InlineData(2, 4, 0.5)]
    [InlineData(8, 4, 0.0)]
    [InlineData(12, 4, 0.0)]
    public void Size_fit_compares_member_count_with_the_target(int members, int target, double expected)
    {
        var assessment = _engine.Assess(Group(target, Clones(1, members, [Zeichnen, Musik, Gaming])));

        Assert.Equal(expected, assessment.SizeFit, 6);
    }

    [Fact]
    public void Shared_interests_are_those_held_by_at_least_half_of_the_members()
    {
        var assessment = _engine.Assess(Group(8,
            Person(1, [Zeichnen, Musik, Gaming]),
            Person(2, [Zeichnen, Musik, Sport]),
            Person(3, [Zeichnen, Fotografie, Kochen]),
            Person(4, [Zeichnen, Fotografie, Reisen])));

        // Zeichnen 4/4, Musik 2/4, Fotografie 2/4. Gaming und die übrigen nur 1/4.
        Assert.Equal([Zeichnen, Musik, Fotografie], assessment.SharedInterestIds);
    }

    [Fact]
    public void The_overall_score_combines_the_three_values_with_the_configured_weights()
    {
        var options = new MatchingOptions();
        var group = Group(8, Clones(1, 4, [Zeichnen, Programmierung, Gaming]));

        var assessment = _engine.Assess(group);

        var expected = options.CohesionWeight * assessment.Cohesion
                       + options.DiversityWeight * assessment.Diversity
                       + options.SizeFitWeight * assessment.SizeFit;
        Assert.Equal(expected, assessment.Overall, 6);
        Assert.InRange(assessment.Overall, 0.0, 1.0);
    }

    [Fact]
    public void Weights_of_the_assessment_can_be_configured()
    {
        var group = Group(8, Clones(1, 4, [Zeichnen, Musik, Gaming]));
        var cohesionOnly = Engine(o => (o.CohesionWeight, o.DiversityWeight, o.SizeFitWeight) = (1, 0, 0));

        Assert.Equal(1.0, cohesionOnly.Assess(group).Overall, 6);
    }
}
