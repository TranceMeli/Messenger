using Messenger.Domain.Groups;
using Messenger.Infrastructure.Matching;

namespace Messenger.Tests.Matching;

public class GroupNamingTests
{
    [Fact]
    public void Two_shared_interests_form_the_name()
    {
        Assert.Equal("Gaming & Zeichnen", GroupNamer.NameFor(["Gaming", "Zeichnen", "Musik"], "Freizeit", new HashSet<string>()));
    }

    [Fact]
    public void One_shared_interest_gets_a_natural_phrase()
    {
        Assert.Equal("Rund um Sport", GroupNamer.NameFor(["Sport"], "Freizeit", new HashSet<string>()));
    }

    [Fact]
    public void Without_shared_interests_the_topic_area_is_used()
    {
        Assert.Equal("Kreativ-Runde", GroupNamer.NameFor([], "Kreativ", new HashSet<string>()));
        Assert.Equal("Neue Gruppe", GroupNamer.NameFor([], null, new HashSet<string>()));
    }

    [Fact]
    public void Duplicate_names_are_numbered()
    {
        var taken = new HashSet<string>();

        var first = GroupNamer.NameFor(["Gaming", "Filme"], null, taken);
        var second = GroupNamer.NameFor(["Gaming", "Filme"], null, taken);
        var third = GroupNamer.NameFor(["Gaming", "Filme"], null, taken);

        Assert.Equal(["Gaming & Filme", "Gaming & Filme 2", "Gaming & Filme 3"], [first, second, third]);
    }

    [Fact]
    public void Names_never_exceed_the_maximum_length()
    {
        var long1 = new string('A', 60);
        var long2 = new string('B', 60);
        var taken = new HashSet<string>();

        var first = GroupNamer.NameFor([long1, long2], null, taken);
        var second = GroupNamer.NameFor([long1, long2], null, taken);

        Assert.True(first.Length <= Group.NameMaxLength);
        Assert.True(second.Length <= Group.NameMaxLength);
        Assert.NotEqual(first, second);
    }
}

public class GroupTopicTests
{
    private static readonly Dictionary<int, string> InterestKeys = new() { [1] = "zeichnen", [10] = "gaming", [13] = "sport", [6] = "programmierung" };
    private static readonly Dictionary<int, string> CategoryKeys = new() { [1] = "kreativ", [2] = "technik-wissen", [3] = "freizeit" };

    [Fact]
    public void Gaming_and_sport_have_their_own_topic_even_inside_the_leisure_category()
    {
        Assert.Equal(GroupTopic.Gaming, GroupTopicResolver.Resolve(3, [10, 1], InterestKeys, CategoryKeys));
        Assert.Equal(GroupTopic.Sport, GroupTopicResolver.Resolve(3, [13], InterestKeys, CategoryKeys));
    }

    [Theory]
    [InlineData(1, GroupTopic.Creativity)]
    [InlineData(2, GroupTopic.Technology)]
    [InlineData(3, GroupTopic.Leisure)]
    public void Other_interests_follow_their_category(int category, GroupTopic expected)
    {
        Assert.Equal(expected, GroupTopicResolver.Resolve(category, [1], InterestKeys, CategoryKeys));
    }

    [Fact]
    public void Unknown_categories_fall_back_to_general()
    {
        Assert.Equal(GroupTopic.General, GroupTopicResolver.Resolve(null, [], InterestKeys, CategoryKeys));
        Assert.Equal(GroupTopic.General, GroupTopicResolver.Resolve(99, [], InterestKeys, CategoryKeys));
    }
}
