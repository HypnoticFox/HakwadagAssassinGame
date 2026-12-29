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
                "in je eentje",
                GameCreatedAt,
                EventAt))
            .ToArray();

        Assert.All(stories, story =>
        {
            AssertFillsSlots(story.English, "Hunter", "Target", "being alone");
            AssertFillsSlots(story.Dutch, "Hunter", "Target", "in je eentje");
            Assert.NotEqual(story.English, story.Dutch);
        });
        Assert.True(stories.Select(story => story.English).Distinct(StringComparer.Ordinal).Count() > 1);
        Assert.True(stories.Select(story => story.Dutch).Distinct(StringComparer.Ordinal).Count() > 1);
    }

    [Fact]
    public void CreateTagConfirmed_FillsConditionSlotWithEachLanguagesOwnText()
    {
        var stories = Enumerable.Range(0, 50)
            .Select(_ => FeedStories.CreateTagConfirmed(
                "Hunter",
                "Target",
                "being alone",
                "in je eentje",
                GameCreatedAt,
                EventAt))
            .ToArray();

        Assert.All(stories, story =>
        {
            Assert.Contains("being alone", story.English);
            Assert.DoesNotContain("in je eentje", story.English);
            Assert.Contains("in je eentje", story.Dutch);
            Assert.DoesNotContain("being alone", story.Dutch);
            AssertNoUnfilledSlots(story.English);
            AssertNoUnfilledSlots(story.Dutch);
        });
    }

    [Fact]
    public void CreateTagDenied_NamesTargetWithoutHunter()
    {
        var story = FeedStories.CreateTagDenied("Target", GameCreatedAt, EventAt);

        Assert.Contains("Target", story.English);
        Assert.DoesNotContain("Hunter", story.English);
        Assert.Contains("Target", story.Dutch);
        Assert.DoesNotContain("Hunter", story.Dutch);
        AssertNoUnfilledSlots(story.English);
        AssertNoUnfilledSlots(story.Dutch);
        Assert.NotEqual(story.English, story.Dutch);
    }

    [Fact]
    public void CreateLeadChange_IncludesBothLeadersWhenReplacingLeader()
    {
        var story = FeedStories.CreateLeadChange("New Leader", "Old Leader", GameCreatedAt, EventAt);

        Assert.Contains("New Leader", story.English);
        Assert.Contains("Old Leader", story.English);
        Assert.Contains("New Leader", story.Dutch);
        Assert.Contains("Old Leader", story.Dutch);
        AssertNoUnfilledSlots(story.English);
        AssertNoUnfilledSlots(story.Dutch);
        Assert.NotEqual(story.English, story.Dutch);
    }

    [Fact]
    public void CreateLeadChange_FirstLeader_OmitsOldLeader()
    {
        var story = FeedStories.CreateLeadChange("New Leader", null, GameCreatedAt, EventAt);

        Assert.Contains("New Leader", story.English);
        Assert.Contains("New Leader", story.Dutch);
        AssertNoUnfilledSlots(story.English);
        AssertNoUnfilledSlots(story.Dutch);
    }

    [Theory]
    [InlineData(BadgeType.FirstBlood, "First Blood", "Eerste Bloed")]
    [InlineData(BadgeType.Revenge, "Revenge", "Revanche")]
    [InlineData(BadgeType.Feud, "Feud", "Vete")]
    [InlineData(BadgeType.Vendetta, "Vendetta", "Vendetta")]
    [InlineData(BadgeType.FinalHour, "Final Hour", "Laatste Uur")]
    [InlineData(BadgeType.HatTrick, "Hat-Trick", "Hattrick")]
    public void CreateBadgeAwarded_FillsSlotsWithHunterTargetAndBadgeName(
        BadgeType badge,
        string badgeName,
        string badgeNameNl)
    {
        var stories = Enumerable.Range(0, 50)
            .Select(_ => FeedStories.CreateBadgeAwarded(badge, "Hunter", "Target", GameCreatedAt, EventAt))
            .ToArray();

        Assert.All(stories, story =>
        {
            Assert.Contains(badgeName, story.English);
            Assert.Contains("Hunter", story.English);
            Assert.Contains("Target", story.English);
            AssertNoUnfilledSlots(story.English);

            Assert.Contains(badgeNameNl, story.Dutch);
            Assert.Contains("Hunter", story.Dutch);
            Assert.Contains("Target", story.Dutch);
            AssertNoUnfilledSlots(story.Dutch);

            Assert.NotEqual(story.English, story.Dutch);
        });
    }

    [Fact]
    public void GetBadgeName_Nl_MatchesExpectedDutchNames()
    {
        Assert.Equal("First Blood", FeedStories.GetBadgeName(BadgeType.FirstBlood));
        Assert.Equal("Eerste Bloed", FeedStories.GetBadgeNameNl(BadgeType.FirstBlood));
        Assert.Equal("Revanche", FeedStories.GetBadgeNameNl(BadgeType.Revenge));
        Assert.Equal("Vete", FeedStories.GetBadgeNameNl(BadgeType.Feud));
        Assert.Equal("Vendetta", FeedStories.GetBadgeNameNl(BadgeType.Vendetta));
        Assert.Equal("Laatste Uur", FeedStories.GetBadgeNameNl(BadgeType.FinalHour));
        Assert.Equal("Hattrick", FeedStories.GetBadgeNameNl(BadgeType.HatTrick));
    }

    [Fact]
    public void CreateTagConfirmed_DutchUsesDutchDayAndTimePhrasing()
    {
        var stories = Enumerable.Range(0, 200)
            .Select(_ => FeedStories.CreateTagConfirmed("Hunter", "Target", "being alone", "in je eentje", GameCreatedAt, EventAt))
            .Select(story => story.Dutch)
            .ToArray();

        // Day phrasing ("dag 3 van het spel") is deterministic and appears in
        // the templates that mention the game day.
        Assert.Contains(stories, story => story.Contains("van het spel", StringComparison.Ordinal));
        Assert.DoesNotContain(stories, story => story.Contains("of the game", StringComparison.Ordinal));
        Assert.DoesNotContain(stories, story => story.Contains("in the morning", StringComparison.Ordinal));
        Assert.DoesNotContain(stories, story => story.Contains("at midnight", StringComparison.Ordinal));
    }

    private static void AssertFillsSlots(string story, string hunter, string target, string condition)
    {
        Assert.Contains(hunter, story);
        Assert.Contains(target, story);
        Assert.Contains(condition, story);
        AssertNoUnfilledSlots(story);
    }

    private static void AssertNoUnfilledSlots(string story)
    {
        Assert.False(string.IsNullOrWhiteSpace(story));
        Assert.DoesNotContain("{", story);
        Assert.DoesNotContain("}", story);
        Assert.DoesNotContain('\n', story);
        Assert.DoesNotContain('\r', story);
    }
}
