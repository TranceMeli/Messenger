using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Matching;

public class MatchingEngineRateTests
{
    private readonly MatchingEngine _engine = Engine();

    private static double Component(MatchScore score, string name) => score.Components[name];

    // --- Interessen --------------------------------------------------------------------------------------------

    [Fact]
    public void Identical_interests_give_full_interest_affinity()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming]), group);

        Assert.Equal(1.0, Component(score, ScoreComponent.Interests), 6);
    }

    [Fact]
    public void Unrelated_interests_give_no_interest_affinity()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Fotografie]));

        var score = _engine.Rate(Person(10, [Gaming, Filme, Buecher]), group);

        Assert.Equal(0.0, Component(score, ScoreComponent.Interests), 6);
    }

    [Fact]
    public void Affinity_grows_with_the_number_of_shared_interests()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Programmierung]));

        var none = _engine.Rate(Person(10, [Gaming, Filme, Buecher]), group).Value;
        var one = _engine.Rate(Person(11, [Zeichnen, Filme, Buecher]), group).Value;
        var two = _engine.Rate(Person(12, [Zeichnen, Musik, Buecher]), group).Value;
        var three = _engine.Rate(Person(13, [Zeichnen, Musik, Programmierung]), group).Value;

        Assert.True(none < one && one < two && two < three);
    }

    [Fact]
    public void Many_interests_are_not_penalised_beyond_the_normalisation_cap()
    {
        // Gruppe teilt nur Zeichnen und Musik. Sechs Interessen, davon zwei gemeinsam: 2 / min(6, 5) = 0,4.
        var group = Group(Clones(1, 3, [Zeichnen, Musik]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Programmierung, Technologie, Gaming, Sport]), group);

        Assert.Equal(0.4, Component(score, ScoreComponent.Interests), 6);
    }

    [Fact]
    public void Interests_held_by_only_part_of_the_group_count_proportionally()
    {
        // Zwei Mitglieder mögen Zeichnen, zwei Musik: jedes Interesse hat das Gewicht 0,5. (0,5 + 0,5) / 3 = 0,333.
        var group = Group(
            Person(1, [Zeichnen, Gaming, Sport]),
            Person(2, [Zeichnen, Gaming, Sport]),
            Person(3, [Musik, Filme, Kochen]),
            Person(4, [Musik, Filme, Kochen]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Reisen]), group);

        Assert.Equal(1.0 / 3.0, Component(score, ScoreComponent.Interests), 6);
    }

    // --- Ziele -------------------------------------------------------------------------------------------------

    [Fact]
    public void Goals_are_optional_and_missing_goals_are_not_counted_as_a_mismatch()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));

        var without = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming]), group);

        Assert.DoesNotContain(ScoreComponent.Goals, without.Components.Keys);
        Assert.Equal(1.0, without.Value, 6);
    }

    [Fact]
    public void Goals_are_ignored_when_the_group_has_none()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], goals: [GoalProjects]), group);

        Assert.DoesNotContain(ScoreComponent.Goals, score.Components.Keys);
    }

    [Fact]
    public void Shared_goals_raise_the_score()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));

        var matching = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], goals: [GoalProjects]), group);
        var different = _engine.Rate(Person(11, [Zeichnen, Musik, Gaming], goals: [GoalCasual]), group);

        Assert.Equal(1.0, Component(matching, ScoreComponent.Goals), 6);
        Assert.Equal(0.0, Component(different, ScoreComponent.Goals), 6);
        Assert.True(matching.Value > different.Value);
    }

    // --- Aktivitätszeiten --------------------------------------------------------------------------------------

    [Fact]
    public void Activity_times_count_when_at_least_half_of_the_group_shares_them()
    {
        var group = Group(
            Person(1, [Zeichnen, Musik, Gaming], times: ActivityTimes.Evening),
            Person(2, [Zeichnen, Musik, Gaming], times: ActivityTimes.Evening | ActivityTimes.Weekend),
            Person(3, [Zeichnen, Musik, Gaming], times: ActivityTimes.Morning));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], times: ActivityTimes.Evening | ActivityTimes.Weekend), group);

        // Abends passt (2 von 3), Wochenende nicht (1 von 3): 1 von 2 Wunschzeiten.
        Assert.Equal(0.5, Component(score, ScoreComponent.ActivityTimes), 6);
    }

    [Fact]
    public void Activity_times_are_skipped_when_either_side_has_no_preference()
    {
        var groupWithTimes = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]).Select(p => p with { ActivityTimes = ActivityTimes.Evening }).ToArray());
        var groupWithout = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]));

        var candidateWithout = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming]), groupWithTimes);
        var candidateWith = _engine.Rate(Person(11, [Zeichnen, Musik, Gaming], times: ActivityTimes.Evening), groupWithout);

        Assert.DoesNotContain(ScoreComponent.ActivityTimes, candidateWithout.Components.Keys);
        Assert.DoesNotContain(ScoreComponent.ActivityTimes, candidateWith.Components.Keys);
    }

    // --- Gruppengröße und Intensität ---------------------------------------------------------------------------

    [Theory]
    [InlineData(4, GroupSizePreference.Small, 1.0)]
    [InlineData(4, GroupSizePreference.Medium, 0.5)]
    [InlineData(4, GroupSizePreference.Large, 0.0)]
    [InlineData(8, GroupSizePreference.Small, 0.5)]
    [InlineData(8, GroupSizePreference.Medium, 1.0)]
    [InlineData(8, GroupSizePreference.Large, 0.5)]
    [InlineData(15, GroupSizePreference.Small, 0.0)]
    [InlineData(15, GroupSizePreference.Medium, 0.5)]
    [InlineData(15, GroupSizePreference.Large, 1.0)]
    public void Group_size_fit_depends_on_how_far_the_preference_is_from_the_group(
        int target, GroupSizePreference preference, double expected)
    {
        var group = Group(target, Clones(1, 3, [Zeichnen, Musik, Gaming]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], size: preference), group);

        Assert.Equal(expected, Component(score, ScoreComponent.GroupSize), 6);
    }

    [Theory]
    [InlineData(ConversationIntensity.Quiet, 0.0)]
    [InlineData(ConversationIntensity.Normal, 0.5)]
    [InlineData(ConversationIntensity.Lively, 1.0)]
    public void Intensity_is_compared_with_the_typical_intensity_of_the_group(ConversationIntensity own, double expected)
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]).Select(p => p with { Intensity = ConversationIntensity.Lively }).ToArray());

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], intensity: own), group);

        Assert.Equal(expected, Component(score, ScoreComponent.Intensity), 6);
    }

    // --- Modi --------------------------------------------------------------------------------------------------

    [Fact]
    public void A_perfect_match_scores_one_when_only_required_data_exists()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming]), group);

        Assert.Equal(1.0, score.Value, 6);
    }

    [Fact]
    public void Interests_only_mode_ignores_goals()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));

        var sameGoal = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], goals: [GoalProjects], mode: MatchingMode.InterestsOnly), group);
        var otherGoal = _engine.Rate(Person(11, [Zeichnen, Musik, Gaming], goals: [GoalCasual], mode: MatchingMode.InterestsOnly), group);

        Assert.Equal(sameGoal.Value, otherGoal.Value, 6);
    }

    [Fact]
    public void Goals_only_mode_prefers_matching_goals_over_matching_interests()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));

        var goalMatch = _engine.Rate(Person(10, [Sport, Kochen, Reisen], goals: [GoalProjects], mode: MatchingMode.GoalsOnly), group).Value;
        var interestMatch = _engine.Rate(Person(11, [Zeichnen, Musik, Gaming], goals: [GoalCasual], mode: MatchingMode.GoalsOnly), group).Value;

        Assert.True(goalMatch > interestMatch);
    }

    [Fact]
    public void Combined_mode_weighs_interests_more_than_goals()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));

        var interestMatch = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], goals: [GoalCasual]), group).Value;
        var goalMatch = _engine.Rate(Person(11, [Sport, Kochen, Reisen], goals: [GoalProjects]), group).Value;

        Assert.True(interestMatch > goalMatch);
    }

    [Fact]
    public void The_candidates_own_mode_decides_the_weights()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));
        var interests = new[] { Sport, Kochen, Reisen };

        var combined = _engine.Rate(Person(10, interests, goals: [GoalProjects]), group).Value;
        var goalsOnly = _engine.Rate(Person(11, interests, goals: [GoalProjects], mode: MatchingMode.GoalsOnly), group).Value;

        Assert.True(goalsOnly > combined);
    }

    // --- Vielfalt ----------------------------------------------------------------------------------------------

    [Fact]
    public void Complementary_mode_rewards_what_the_candidate_adds_when_there_is_a_shared_basis()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik]));

        var broadening = _engine.Rate(Person(10, [Zeichnen, Programmierung], mode: MatchingMode.Complementary), group);
        var nothingNew = _engine.Rate(Person(11, [Zeichnen, Musik], mode: MatchingMode.Complementary), group);

        // Programmierung kennt in der Gruppe niemand: 1 von 2 Interessen des Kandidaten ist neu für sie.
        Assert.Equal(0.5, Component(broadening, ScoreComponent.Diversity), 6);
        Assert.Equal(0.0, Component(nothingNew, ScoreComponent.Diversity), 6);
    }

    [Fact]
    public void Complementary_mode_gives_no_credit_without_a_shared_basis()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik]));

        var score = _engine.Rate(Person(10, [Programmierung, Technologie], mode: MatchingMode.Complementary), group);

        Assert.Equal(0.0, Component(score, ScoreComponent.Diversity), 6);
        Assert.DoesNotContain(score.Reasons, r => r.Code == MatchReasonCodes.ComplementaryInterests);
    }

    [Fact]
    public void Complementary_mode_names_what_the_candidate_adds_as_reason()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik]));

        var score = _engine.Rate(Person(10, [Zeichnen, Programmierung], mode: MatchingMode.Complementary), group);

        var reason = Assert.Single(score.Reasons, r => r.Code == MatchReasonCodes.ComplementaryInterests);
        Assert.Equal(["Programmierung"], reason.Items);
    }

    [Fact]
    public void Discovery_mode_rewards_interests_the_candidate_does_not_have_yet()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Musikproduktion]));

        var score = _engine.Rate(Person(10, [Zeichnen, Programmierung], mode: MatchingMode.Discovery), group);

        // Die Gruppe hat drei Interessen, der Kandidat kennt eines davon: 2 von 3 sind neu für ihn.
        Assert.Equal(2.0 / 3.0, Component(score, ScoreComponent.Diversity), 6);
        var reason = Assert.Single(score.Reasons, r => r.Code == MatchReasonCodes.NewPerspectives);
        Assert.Equal(["Musik", "Musikproduktion"], reason.Items);
    }

    [Fact]
    public void Diversity_is_not_scored_in_modes_without_it()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik]));

        var score = _engine.Rate(Person(10, [Zeichnen, Programmierung]), group);

        Assert.DoesNotContain(ScoreComponent.Diversity, score.Components.Keys);
    }

    [Fact]
    public void Openness_scales_how_much_diversity_counts()
    {
        var group = Group(Clones(1, 4, [Zeichnen, Musik, Musikproduktion, Fotografie, KreativeProjekte]));
        double Rated(OpennessLevel level) =>
            _engine.Rate(Person(10, [Zeichnen, Programmierung], mode: MatchingMode.Discovery, openness: level), group).Value;

        // Der Kandidat bringt viel Neues (hohe Vielfalt) bei mäßiger Überschneidung: Offenheit hebt den Wert.
        Assert.True(Rated(OpennessLevel.Low) < Rated(OpennessLevel.Medium));
        Assert.True(Rated(OpennessLevel.Medium) < Rated(OpennessLevel.High));
    }

    // --- Gründe ------------------------------------------------------------------------------------------------

    [Fact]
    public void Shared_interests_are_named_strongest_first()
    {
        var group = Group(
            Person(1, [Zeichnen, Musik, Gaming]),
            Person(2, [Zeichnen, Fotografie, Gaming]),
            Person(3, [Zeichnen, Musik, Sport]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Fotografie, Reisen]), group);

        // Zeichnen: alle drei (1,0). Musik: zwei von drei (0,67). Fotografie: einer von drei und damit unter der Schwelle.
        var reason = Assert.Single(score.Reasons, r => r.Code == MatchReasonCodes.SharedInterests);
        Assert.Equal(["Zeichnen", "Musik"], reason.Items);
    }

    [Fact]
    public void Shared_goals_are_named()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects, GoalLearning]));

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], goals: [GoalProjects]), group);

        var reason = Assert.Single(score.Reasons, r => r.Code == MatchReasonCodes.SharedGoals);
        Assert.Equal(["Gemeinsame Projekte"], reason.Items);
    }

    [Fact]
    public void Similar_activity_times_and_a_fitting_group_size_are_reported()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming]).Select(p => p with { ActivityTimes = ActivityTimes.Evening }).ToArray());

        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming], times: ActivityTimes.Evening), group);

        Assert.Equal(["Evening"], Assert.Single(score.Reasons, r => r.Code == MatchReasonCodes.SimilarActivityTimes).Items);
        Assert.Equal(["Medium"], Assert.Single(score.Reasons, r => r.Code == MatchReasonCodes.GroupSizeFit).Items);
    }

    [Fact]
    public void No_shared_interests_means_no_interest_reason()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Fotografie]));

        var score = _engine.Rate(Person(10, [Gaming, Filme, Buecher]), group);

        Assert.DoesNotContain(score.Reasons, r => r.Code == MatchReasonCodes.SharedInterests);
    }

    // --- Randfälle ---------------------------------------------------------------------------------------------

    [Fact]
    public void An_empty_group_has_no_affinity()
    {
        var score = _engine.Rate(Person(10, [Zeichnen, Musik, Gaming]), Group());

        Assert.Equal(0.0, score.Value);
        Assert.Empty(score.Reasons);
    }

    [Fact]
    public void Scores_always_stay_between_zero_and_one()
    {
        var group = Group(Clones(1, 5, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));
        var candidates = new[]
        {
            Person(10, [Zeichnen, Musik, Gaming], [GoalProjects], mode: MatchingMode.Complementary, openness: OpennessLevel.High),
            Person(11, [Sport, Kochen, Reisen], [GoalCasual], mode: MatchingMode.Discovery, openness: OpennessLevel.Low),
            Person(12, [Zeichnen], null, mode: MatchingMode.GoalsOnly),
        };

        foreach (var candidate in candidates)
        {
            var value = _engine.Rate(candidate, group).Value;
            Assert.InRange(value, 0.0, 1.0);
        }
    }

    [Fact]
    public void Rating_is_deterministic()
    {
        var group = Group(Clones(1, 4, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));
        var candidate = Person(10, [Zeichnen, Programmierung, Gaming], [GoalProjects], MatchingMode.Discovery);

        var first = _engine.Rate(candidate, group);
        var second = _engine.Rate(candidate, group);

        Assert.Equal(first.Value, second.Value);
        Assert.Equal(first.Reasons.Select(r => r.Code), second.Reasons.Select(r => r.Code));
    }

    [Fact]
    public void Weights_can_be_configured()
    {
        var group = Group(Clones(1, 3, [Zeichnen, Musik, Gaming], goals: [GoalProjects]));
        var candidate = Person(10, [Sport, Kochen, Reisen], goals: [GoalProjects]);

        var standard = Engine().Rate(candidate, group).Value;
        var goalsHeavy = Engine(o => o.Weights[MatchingMode.Combined] = new ModeWeights(0.05, 0.85, 0.0, 0.05, 0.05, 0.0))
            .Rate(candidate, group).Value;

        Assert.True(goalsHeavy > standard);
    }
}
