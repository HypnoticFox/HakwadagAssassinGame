using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class FeedStoriesTests
{
    private static readonly DateTimeOffset GameCreatedAt =
        new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EventAt =
        new(2026, 1, 3, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateTagConfirmed_FillsSlotsAndProducesVariedStories()
    {
        var stories = Enumerable.Range(0, 100)
            .Select(_ => FeedStories.CreateTagConfirmed(
                "Hunter",
                "Target",
                "being alone",
                GameCreatedAt,
                EventAt))
            .ToArray();

        Assert.All(stories, story =>
        {
            Assert.Contains("Hunter", story);
            Assert.Contains("Target", story);
            Assert.Contains("being alone", story);
            Assert.DoesNotContain("{", story);
            Assert.DoesNotContain("}", story);
            Assert.DoesNotContain('\n', story);
            Assert.DoesNotContain('\r', story);
        });
        Assert.True(stories.Distinct(StringComparer.Ordinal).Count() > 1);
    }

    [Fact]
    public void CreateTagDenied_NamesTargetWithoutHunter()
    {
        var story = FeedStories.CreateTagDenied("Target", GameCreatedAt, EventAt);

        Assert.Contains("Target", story);
        Assert.DoesNotContain("Hunter", story);
        Assert.DoesNotContain("{", story);
        Assert.DoesNotContain("}", story);
    }

    [Fact]
    public void CreateLeadChange_IncludesBothLeadersWhenReplacingLeader()
    {
        var story = FeedStories.CreateLeadChange("New Leader", "Old Leader", GameCreatedAt, EventAt);

        Assert.Contains("New Leader", story);
        Assert.Contains("Old Leader", story);
        Assert.DoesNotContain("{", story);
        Assert.DoesNotContain("}", story);
    }

    [Theory]
    [InlineData(BadgeType.FirstBlood, "First Blood")]
    [InlineData(BadgeType.Revenge, "Revenge")]
    [InlineData(BadgeType.Feud, "Feud")]
    [InlineData(BadgeType.Vendetta, "Vendetta")]
    [InlineData(BadgeType.FinalHour, "Final Hour")]
    [InlineData(BadgeType.HatTrick, "Hat-Trick")]
    public void CreateBadgeAwarded_FillsSlotsWithHunterTargetAndBadgeName(BadgeType badge, string badgeName)
    {
        var stories = Enumerable.Range(0, 50)
            .Select(_ => FeedStories.CreateBadgeAwarded(badge, "Hunter", "Target", GameCreatedAt, EventAt))
            .ToArray();

        Assert.All(stories, story =>
        {
            Assert.Contains(badgeName, story);
            Assert.Contains("Hunter", story);
            Assert.Contains("Target", story);
            Assert.DoesNotContain("{", story);
            Assert.DoesNotContain("}", story);
        });
    }

    [Fact]
    public void CreateBadgeAwarded_FirstBlood_NamesTheBadgeAndBothPlayers()
    {
        var story = FeedStories.CreateBadgeAwarded(BadgeType.FirstBlood, "Hunter", "Target", GameCreatedAt, EventAt);

        Assert.Contains("First Blood", story);
        Assert.Contains("Hunter", story);
        Assert.Contains("Target", story);
        Assert.Equal("First Blood", FeedStories.GetBadgeName(BadgeType.FirstBlood));
    }
}
