using Messenger.Domain.Matching;
using Messenger.Domain.Matching.Engine;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Matching;

/// <summary>Kaltstart (ADR-003): Aus dem Pool wartender Nutzer entstehen neue Gruppen.</summary>
public class GroupProposalTests
{
    private readonly MatchingEngine _engine = Engine();
    private static readonly int[] Creative = [Zeichnen, Musik, Fotografie];
    private static readonly int[] Gamer = [Gaming, Filme, Buecher];
    private static readonly int[] Techie = [Programmierung, Technologie, Wissenschaft];

    [Fact]
    public void Four_like_minded_people_form_a_group()
    {
        var proposals = _engine.ProposeGroups(Clones(1, 4, Creative));

        var proposal = Assert.Single(proposals);
        Assert.Equal(4, proposal.MemberIds.Count);
        Assert.Equal([Zeichnen, Musik, Fotografie], proposal.SharedInterestIds);
        Assert.Equal(1, proposal.DominantCategoryId);
    }

    [Fact]
    public void Three_people_are_not_enough_for_a_group()
    {
        Assert.Empty(_engine.ProposeGroups(Clones(1, 3, Creative)));
    }

    [Fact]
    public void The_minimum_group_size_can_be_configured()
    {
        var small = Engine(o => o.MinGroupSize = 3);

        Assert.Single(small.ProposeGroups(Clones(1, 3, Creative)));
    }

    [Fact]
    public void An_empty_pool_creates_nothing()
    {
        Assert.Empty(_engine.ProposeGroups([]));
    }

    [Fact]
    public void Different_interest_clusters_end_up_in_different_groups()
    {
        // Abwechselnd in den Pool eingetragen, damit die Reihenfolge das Ergebnis nicht erklärt.
        var creative = Clones(1, 4, Creative);
        var gamers = Clones(11, 4, Gamer);
        var pool = creative.Zip(gamers, (c, g) => new[] { c, g }).SelectMany(x => x).ToList();

        var proposals = _engine.ProposeGroups(pool);

        Assert.Equal(2, proposals.Count);
        var creativeIds = creative.Select(c => c.UserId).ToHashSet();
        var gamerIds = gamers.Select(g => g.UserId).ToHashSet();
        Assert.Contains(proposals, p => creativeIds.SetEquals(p.MemberIds));
        Assert.Contains(proposals, p => gamerIds.SetEquals(p.MemberIds));
    }

    [Fact]
    public void Three_clusters_yield_three_groups_and_nobody_is_in_two()
    {
        var pool = Clones(1, 4, Creative).Concat(Clones(11, 4, Gamer)).Concat(Clones(21, 5, Techie)).ToList();

        var proposals = _engine.ProposeGroups(pool);

        Assert.Equal(3, proposals.Count);
        var all = proposals.SelectMany(p => p.MemberIds).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void An_outlier_is_left_in_the_pool()
    {
        var outlier = Person(99, [Sport, Kochen, Reisen]);
        var pool = Clones(1, 4, Creative).Append(outlier).ToList();

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.DoesNotContain(outlier.UserId, proposal.MemberIds);
        Assert.Equal(4, proposal.MemberIds.Count);
    }

    [Fact]
    public void An_outlier_at_the_front_of_the_queue_does_not_block_the_others()
    {
        var outlier = Person(99, [Sport, Kochen, Reisen]);
        var pool = new[] { outlier }.Concat(Clones(1, 4, Creative)).ToList();

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.DoesNotContain(outlier.UserId, proposal.MemberIds);
    }

    [Fact]
    public void People_who_paused_or_have_too_few_interests_are_never_proposed()
    {
        var paused = Person(50, Creative, allow: false);
        var thin = Person(51, [Zeichnen]);
        var pool = Clones(1, 4, Creative).Concat([paused, thin]).ToList();

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.DoesNotContain(paused.UserId, proposal.MemberIds);
        Assert.DoesNotContain(thin.UserId, proposal.MemberIds);
    }

    [Fact]
    public void Ineligible_people_do_not_count_towards_the_minimum()
    {
        var pool = Clones(1, 3, Creative).Append(Person(50, Creative, allow: false)).ToList();

        Assert.Empty(_engine.ProposeGroups(pool));
    }

    [Fact]
    public void A_person_listed_twice_counts_once()
    {
        var people = Clones(1, 3, Creative);
        var pool = people.Concat([people[0]]).ToList();

        Assert.Empty(_engine.ProposeGroups(pool));
    }

    [Fact]
    public void The_person_who_waited_longest_seeds_the_group()
    {
        var pool = Clones(1, 5, Creative);

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.Equal(Id(1), proposal.MemberIds[0]);
    }

    [Fact]
    public void Early_birds_are_preferred_when_more_people_fit_than_the_group_takes()
    {
        // Alle wünschen sich kleine Gruppen (Zielgröße 4). Von sechs passenden Personen kommen die ersten vier hinein.
        var pool = Clones(1, 6, Creative, size: GroupSizePreference.Small);

        var proposals = _engine.ProposeGroups(pool);

        var first = proposals[0];
        Assert.Equal([Id(1), Id(2), Id(3), Id(4)], first.MemberIds);
        Assert.Equal(4, first.TargetSize);
    }

    [Fact]
    public void The_target_size_follows_the_preferences_of_the_members()
    {
        var small = Assert.Single(_engine.ProposeGroups(Clones(1, 4, Creative, size: GroupSizePreference.Small)));
        var medium = Assert.Single(_engine.ProposeGroups(Clones(1, 4, Creative, size: GroupSizePreference.Medium)));
        var large = Assert.Single(_engine.ProposeGroups(Clones(1, 4, Creative, size: GroupSizePreference.Large)));

        Assert.Equal(4, small.TargetSize);
        Assert.Equal(8, medium.TargetSize);
        Assert.Equal(15, large.TargetSize);
    }

    [Fact]
    public void Every_member_gets_a_score_with_reasons()
    {
        var proposal = Assert.Single(_engine.ProposeGroups(Clones(1, 4, Creative, goals: [GoalProjects])));

        Assert.Equal(4, proposal.MemberScores.Count);
        Assert.All(proposal.MemberIds, id =>
        {
            var score = proposal.MemberScores[id];
            Assert.True(score.Value > 0.9);
            Assert.Contains(score.Reasons, r => r.Code == MatchReasonCodes.SharedInterests);
            Assert.Contains(score.Reasons, r => r.Code == MatchReasonCodes.SharedGoals);
        });
    }

    [Fact]
    public void The_proposal_carries_the_assessment_and_the_mode_of_the_first_member()
    {
        var pool = Clones(1, 4, Creative).Select((p, i) => i == 0 ? p with { Mode = MatchingMode.InterestsOnly } : p).ToList();

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.Equal(MatchingMode.InterestsOnly, proposal.Mode);
        Assert.True(proposal.Assessment.Cohesion >= 0.9);
    }

    [Fact]
    public void Loosely_connected_groups_are_not_created_even_if_the_assignment_score_is_lowered()
    {
        var pool = new[]
        {
            Person(1, Creative), Person(2, Gamer), Person(3, Techie), Person(4, [Sport, Kochen, Reisen]),
        };
        var lenient = Engine(o => o.MinAssignmentScore = 0.1);

        Assert.Empty(lenient.ProposeGroups(pool));
    }

    [Fact]
    public void Proposing_is_deterministic_and_leaves_the_input_untouched()
    {
        var pool = Clones(1, 4, Creative).Concat(Clones(11, 4, Gamer)).ToList();
        var before = pool.Select(p => p.UserId).ToList();

        var first = _engine.ProposeGroups(pool);
        var second = _engine.ProposeGroups(pool);

        Assert.Equal(before, pool.Select(p => p.UserId));
        Assert.Equal(first.Select(p => p.MemberIds), second.Select(p => p.MemberIds));
    }

    [Fact]
    public void Dominant_category_is_the_topic_area_with_the_most_weight()
    {
        var pool = Clones(1, 4, [Gaming, Filme, Buecher]);

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.Equal(3, proposal.DominantCategoryId);
    }

    [Fact]
    public void Complementary_seekers_can_form_a_group_with_a_shared_basis()
    {
        // Gemeinsame Basis Zeichnen, dazu jeweils etwas anderes: ergänzend, aber nicht beliebig.
        var pool = new[]
        {
            Person(1, [Zeichnen, Musik, Programmierung], mode: MatchingMode.Complementary),
            Person(2, [Zeichnen, Fotografie, Technologie], mode: MatchingMode.Complementary),
            Person(3, [Zeichnen, KreativeProjekte, Wissenschaft], mode: MatchingMode.Complementary),
            Person(4, [Zeichnen, Musikproduktion, Gesellschaft], mode: MatchingMode.Complementary),
        };

        var proposal = Assert.Single(_engine.ProposeGroups(pool));

        Assert.Equal(4, proposal.MemberIds.Count);
        Assert.Equal(Zeichnen, proposal.SharedInterestIds[0]);
    }

    [Fact]
    public void Scale_test_many_people_are_grouped_without_overlaps()
    {
        var pool = new List<CandidateProfile>();
        for (var cluster = 0; cluster < 5; cluster++)
        {
            int[] interests = cluster switch
            {
                0 => [Zeichnen, Musik, Fotografie],
                1 => [Programmierung, Technologie, Wissenschaft],
                2 => [Gaming, Filme, Buecher],
                3 => [Sport, Kochen, Reisen],
                _ => [Gesellschaft, KreativeProjekte, Musikproduktion],
            };
            pool.AddRange(Clones(1 + cluster * 100, 6, interests, size: GroupSizePreference.Small));
        }

        var proposals = _engine.ProposeGroups(pool);

        // Wer kleine Gruppen wünscht, füllt sie bis zur Zielgröße 4. Die zwei Übrigen je Cluster warten auf weitere
        // Gleichgesinnte oder auf einen freien Platz in einer bestehenden Gruppe (Schritt 5).
        var all = proposals.SelectMany(p => p.MemberIds).ToList();
        Assert.Equal(5, proposals.Count);
        Assert.All(proposals, p => Assert.Equal(4, p.MemberIds.Count));
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.Equal(20, all.Count);
    }
}
