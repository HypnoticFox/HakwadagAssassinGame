using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class RevengeRulesTests
{
    private static readonly Guid LeaderId = Guid.NewGuid();
    private static readonly Guid PlayerId = Guid.NewGuid();
    private static readonly Guid OtherId = Guid.NewGuid();
    private static readonly Guid GameId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();

    private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private static Game CreateGame(
        int basePointsPerTag = 100,
        int comebackThresholdTags = 2,
        int comebackBonusPoints = 50,
        int comebackWindowHours = 12,
        int revengeBonusPoints = 50,
        int finalStretchHours = 2,
        DateTimeOffset? scheduledEndAt = null,
        DateTimeOffset? createdAt = null) =>
        Game.Create(
            "Test",
            "CODE",
            scheduledEndAt,
            10,
            basePointsPerTag,
            id: GameId,
            comebackThresholdTags: comebackThresholdTags,
            comebackBonusPoints: comebackBonusPoints,
            comebackWindowHours: comebackWindowHours,
            revengeBonusPoints: revengeBonusPoints,
            finalStretchHours: finalStretchHours,
            createdAt: createdAt ?? Now.AddHours(-13));

    private static GamePlayer Membership(Guid playerId, int score)
    {
        var membership = GamePlayer.Create(GameId, playerId);
        membership.AddScore(score);
        return membership;
    }

    private static TagRecord Tag(
        Guid hunterId,
        Guid targetId,
        DateTimeOffset completedAt,
        TagStatus status = TagStatus.Confirmed,
        DateTimeOffset? assignmentAssignedAt = null,
        bool isRevenge = false) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            hunterId,
            targetId,
            status,
            completedAt,
            assignmentAssignedAt ?? completedAt.AddHours(-1),
            isRevenge);

    // ── Behind ───────────────────────────────────────────────────────────

    [Fact]
    public void IsBehind_TiedScores_NobodyIsBehind()
    {
        var game = CreateGame();
        var memberships = new List<GamePlayer> { Membership(LeaderId, 300), Membership(PlayerId, 300) };

        Assert.False(RevengeRules.IsBehind(game, memberships, LeaderId));
        Assert.False(RevengeRules.IsBehind(game, memberships, PlayerId));
    }

    [Fact]
    public void IsBehind_FourTagsVersusZeroTags_ZeroScorePlayersAreBehind()
    {
        var game = CreateGame();
        var memberships = new List<GamePlayer>
        {
            Membership(LeaderId, 400),
            Membership(PlayerId, 0),
            Membership(OtherId, 0)
        };

        Assert.False(RevengeRules.IsBehind(game, memberships, LeaderId));
        Assert.True(RevengeRules.IsBehind(game, memberships, PlayerId));
        Assert.True(RevengeRules.IsBehind(game, memberships, OtherId));
        Assert.Equal(4, RevengeRules.ToTagCount(game, RevengeRules.GetLeaderGap(game, memberships, PlayerId)));
    }

    [Fact]
    public void IsBehind_GapExactlyAtThreshold_IsBehind()
    {
        var game = CreateGame(comebackThresholdTags: 3);
        var memberships = new List<GamePlayer> { Membership(LeaderId, 500), Membership(PlayerId, 200) };

        Assert.True(RevengeRules.IsBehind(game, memberships, PlayerId));
    }

    [Fact]
    public void IsBehind_GapOnePointBelowThreshold_IsNotBehind()
    {
        var game = CreateGame();
        var memberships = new List<GamePlayer> { Membership(LeaderId, 300), Membership(PlayerId, 101) };

        Assert.False(RevengeRules.IsBehind(game, memberships, PlayerId));
    }

    [Fact]
    public void IsBehind_LeaderOrNonParticipant_IsNotBehind()
    {
        var game = CreateGame();
        var leader = Membership(LeaderId, 400);
        var nonParticipating = Membership(PlayerId, 0);
        nonParticipating.SetParticipating(false);
        var inactive = Membership(OtherId, 0);
        inactive.Deactivate();
        var memberships = new List<GamePlayer> { leader, nonParticipating, inactive };

        Assert.False(RevengeRules.IsBehind(game, memberships, LeaderId));
        Assert.False(RevengeRules.IsBehind(game, memberships, PlayerId));
        Assert.False(RevengeRules.IsBehind(game, memberships, OtherId));
        Assert.False(RevengeRules.IsBehind(game, memberships, Guid.NewGuid()));
    }

    [Fact]
    public void IsBehind_NonParticipatingPlayerWithHighScore_DoesNotCountAsLeader()
    {
        var game = CreateGame();
        var spectator = Membership(LeaderId, 1000);
        spectator.SetParticipating(false);
        var memberships = new List<GamePlayer> { spectator, Membership(PlayerId, 150), Membership(OtherId, 0) };

        Assert.False(RevengeRules.IsBehind(game, memberships, PlayerId));
        Assert.Equal(150, RevengeRules.GetLeaderGap(game, memberships, OtherId));
    }

    [Fact]
    public void ToTagCount_RoundsDownAndCountsAtLeastOne()
    {
        var game = CreateGame(basePointsPerTag: 100);

        Assert.Equal(0, RevengeRules.ToTagCount(game, 0));
        Assert.Equal(1, RevengeRules.ToTagCount(game, 50));
        Assert.Equal(2, RevengeRules.ToTagCount(game, 250));
        Assert.Equal(1, RevengeRules.ToTagCount(CreateGame(basePointsPerTag: 0), 30));
    }

    // ── Comeback window ──────────────────────────────────────────────────

    [Fact]
    public void QualifiesForComebackBonus_NeverTagged_Qualifies()
    {
        var game = CreateGame();

        Assert.True(RevengeRules.QualifiesForComebackBonus(game, [], PlayerId, Now));
    }

    [Fact]
    public void QualifiesForComebackBonus_LastTagElevenHoursFiftyNineMinutesAgo_DoesNotQualify()
    {
        var game = CreateGame();
        var tags = new[] { Tag(PlayerId, TargetId, Now.AddHours(-11).AddMinutes(-59)) };

        Assert.False(RevengeRules.QualifiesForComebackBonus(game, tags, PlayerId, Now));
    }

    [Fact]
    public void QualifiesForComebackBonus_LastTagTwelveHoursOneMinuteAgo_Qualifies()
    {
        var game = CreateGame();
        var tags = new[] { Tag(PlayerId, TargetId, Now.AddHours(-12).AddMinutes(-1)) };

        Assert.True(RevengeRules.QualifiesForComebackBonus(game, tags, PlayerId, Now));
    }

    [Fact]
    public void QualifiesForComebackBonus_LastTagExactlyWindowAgo_DoesNotQualify()
    {
        var game = CreateGame();
        var tags = new[] { Tag(PlayerId, TargetId, Now.AddHours(-12)) };

        Assert.False(RevengeRules.QualifiesForComebackBonus(game, tags, PlayerId, Now));
    }

    [Fact]
    public void QualifiesForComebackBonus_OnlyConsidersTheHunterConfirmedTags()
    {
        var game = CreateGame();
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddMinutes(-5)),
            Tag(PlayerId, TargetId, Now.AddHours(-13), TagStatus.Denied)
        };

        Assert.True(RevengeRules.QualifiesForComebackBonus(game, tags, PlayerId, Now));
    }

    // ── Comeback window: game age ────────────────────────────────────────

    [Fact]
    public void QualifiesForComebackBonus_GameElevenHoursFiftyNineMinutesOld_NeverTagged_DoesNotQualify()
    {
        var game = CreateGame(createdAt: Now.AddHours(-11).AddMinutes(-59));

        Assert.False(RevengeRules.QualifiesForComebackBonus(game, [], PlayerId, Now));
    }

    [Fact]
    public void QualifiesForComebackBonus_GameExactlyWindowOld_NeverTagged_Qualifies()
    {
        var game = CreateGame(createdAt: Now.AddHours(-12));

        Assert.True(RevengeRules.QualifiesForComebackBonus(game, [], PlayerId, Now));
    }

    [Theory]
    [InlineData(11, 59, false)]
    [InlineData(12, 0, true)]
    public void IsComebackWindowElapsed_GameAgeBoundary(int hours, int minutes, bool expected)
    {
        var game = CreateGame(createdAt: Now.AddHours(-hours).AddMinutes(-minutes));

        Assert.Equal(expected, RevengeRules.IsComebackWindowElapsed(game, Now));
    }

    // ── Stacking ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false, false, false, 0)]
    [InlineData(true, false, false, 0)]
    [InlineData(true, true, false, 50)]
    [InlineData(true, false, true, 50)]
    [InlineData(true, true, true, 100)]
    [InlineData(false, true, true, 0)]
    public void CalculateBonusPoints_StacksComebackAndRevengeForBehindHunters(
        bool isBehind,
        bool qualifiesForComeback,
        bool isRevenge,
        int expected)
    {
        var game = CreateGame();

        Assert.Equal(expected, RevengeRules.CalculateBonusPoints(game, isBehind, qualifiesForComeback, isRevenge));
    }

    // ── Badges ───────────────────────────────────────────────────────────

    [Fact]
    public void EvaluateBadges_FirstConfirmedTagOfGame_EarnsFirstBlood()
    {
        var game = CreateGame();

        var badges = RevengeRules.EvaluateBadges(game, [], PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.FirstBlood], badges);
    }

    [Fact]
    public void EvaluateBadges_SecondConfirmedTag_EarnsNoFirstBlood()
    {
        var game = CreateGame();
        var tags = new[] { Tag(OtherId, TargetId, Now.AddHours(-1)) };

        Assert.Empty(RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now));
    }

    [Fact]
    public void EvaluateBadges_TagBackOnFirstTagByTarget_EarnsRevenge()
    {
        var game = CreateGame();
        var tags = new[] { Tag(TargetId, PlayerId, Now.AddHours(-1)) };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.Revenge], badges);
        Assert.Equal(0, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Fact]
    public void EvaluateBadges_TagOnUnrelatedPlayer_EarnsNoRevengeBadge()
    {
        var game = CreateGame();
        var tags = new[] { Tag(OtherId, PlayerId, Now.AddHours(-1)), Tag(TargetId, OtherId, Now.AddHours(-2)) };

        Assert.Empty(RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now));
    }

    [Fact]
    public void EvaluateBadges_OnePriorTagBackBetweenPair_EarnsFeud()
    {
        var game = CreateGame();
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-3)),
            Tag(PlayerId, TargetId, Now.AddHours(-2))
        };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.Feud], badges);
        Assert.Equal(1, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Fact]
    public void EvaluateBadges_TwoPriorTagBacksBetweenPair_EarnsVendetta()
    {
        var game = CreateGame();
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-50)),
            Tag(PlayerId, TargetId, Now.AddHours(-49)),
            Tag(TargetId, PlayerId, Now.AddHours(-48)),
            Tag(PlayerId, TargetId, Now.AddHours(-47))
        };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.Vendetta], badges);
        Assert.Equal(2, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Theory]
    [InlineData(0, 0, 0)] // unrelated pair, no tags either way
    [InlineData(0, 1, 0)] // target tagged hunter once, hunter never tagged back
    [InlineData(0, 2, 0)] // target tagged hunter twice, hunter never tagged back
    [InlineData(1, 1, 1)] // one completed exchange
    [InlineData(1, 3, 1)] // one completed exchange, then target ahead by two
    [InlineData(2, 2, 2)] // two completed exchanges
    [InlineData(2, 4, 2)] // two completed exchanges, target ahead
    [InlineData(3, 2, 2)] // two completed exchanges, hunter ahead
    public void GetChainLevel_CountsCompletedMutualExchanges(int backByHunter, int backByTarget, int expected)
    {
        var tags = new List<TagRecord>();
        for (var i = 0; i < backByHunter; i++)
        {
            tags.Add(Tag(PlayerId, TargetId, Now.AddHours(-i - 1)));
        }

        for (var i = 0; i < backByTarget; i++)
        {
            tags.Add(Tag(TargetId, PlayerId, Now.AddHours(-i - 1)));
        }

        Assert.Equal(expected, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Fact]
    public void EvaluateBadges_TargetTaggedHunterTwice_FirstTagBackEarnsRevengeNotFeud()
    {
        // The target tagged the hunter twice and the hunter never tagged back: the hunter's first
        // tag-back is a first mutual step and must award Revenge, not Feud despite two pair tags.
        var game = CreateGame();
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-3)),
            Tag(TargetId, PlayerId, Now.AddHours(-2))
        };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.Revenge], badges);
        Assert.Equal(0, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Fact]
    public void EvaluateBadges_OneCompletedExchangeThenTwoExtraIncoming_EarnsFeud()
    {
        // One full exchange completed, then the target tagged the hunter twice more: the hunter's next
        // tag-back completes a second mutual exchange (min(1, 3) = 1) and earns Feud.
        var game = CreateGame();
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-5)),
            Tag(PlayerId, TargetId, Now.AddHours(-4)),
            Tag(TargetId, PlayerId, Now.AddHours(-3)),
            Tag(TargetId, PlayerId, Now.AddHours(-2))
        };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.Feud], badges);
        Assert.Equal(1, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Fact]
    public void EvaluateBadges_ThirdCompletedMutualExchange_EarnsVendetta()
    {
        // Two exchanges completed, the target tagged four times overall: the hunter's third tag-back
        // completes a third mutual exchange (min(2, 4) = 2) and earns Vendetta.
        var game = CreateGame();
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-50)),
            Tag(PlayerId, TargetId, Now.AddHours(-49)),
            Tag(TargetId, PlayerId, Now.AddHours(-48)),
            Tag(PlayerId, TargetId, Now.AddHours(-47)),
            Tag(TargetId, PlayerId, Now.AddHours(-46)),
            Tag(TargetId, PlayerId, Now.AddHours(-45))
        };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.Vendetta], badges);
        Assert.Equal(2, RevengeRules.GetChainLevel(tags, PlayerId, TargetId));
    }

    [Fact]
    public void EvaluateBadges_TagBackNeverAwardsRevengeAndFeudForTheSameTag()
    {
        var game = CreateGame();
        var tags = new[] { Tag(TargetId, PlayerId, Now.AddHours(-3)), Tag(PlayerId, TargetId, Now.AddHours(-2)) };

        var badges = RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now);

        Assert.DoesNotContain(BadgeType.Revenge, badges);
        Assert.Equal(1, badges.Count(badge => badge is BadgeType.Revenge or BadgeType.Feud or BadgeType.Vendetta));
    }

    [Fact]
    public void EvaluateBadges_TagOneSecondBeforeFinalStretch_EarnsNoFinalHour()
    {
        var game = CreateGame(scheduledEndAt: Now.AddHours(2).AddSeconds(1));

        Assert.Empty(RevengeRules.EvaluateBadges(game, [Tag(OtherId, TargetId, Now.AddDays(-1))], PlayerId, TargetId, Now));
    }

    [Fact]
    public void EvaluateBadges_TagExactlyAtStartOfFinalStretch_EarnsFinalHour()
    {
        var game = CreateGame(scheduledEndAt: Now.AddHours(2));

        var badges = RevengeRules.EvaluateBadges(game, [Tag(OtherId, TargetId, Now.AddDays(-1))], PlayerId, TargetId, Now);

        Assert.Equal([BadgeType.FinalHour], badges);
    }

    [Fact]
    public void EvaluateBadges_FinalStretchWhenFinalHourAlreadyEarned_EarnsNoSecondFinalHour()
    {
        var game = CreateGame(scheduledEndAt: Now.AddHours(2));

        var badges = RevengeRules.EvaluateBadges(
            game,
            [Tag(OtherId, TargetId, Now.AddDays(-1))],
            PlayerId,
            TargetId,
            Now,
            [BadgeType.FinalHour]);

        Assert.Empty(badges);
    }

    [Fact]
    public void EvaluateBadges_FinalStretchWhenOnlyOtherBadgesEarned_StillEarnsFinalHour()
    {
        var game = CreateGame(scheduledEndAt: Now.AddHours(2));

        var badges = RevengeRules.EvaluateBadges(
            game,
            [Tag(OtherId, TargetId, Now.AddDays(-1))],
            PlayerId,
            TargetId,
            Now,
            [BadgeType.HatTrick]);

        Assert.Equal([BadgeType.FinalHour], badges);
    }

    [Fact]
    public void EvaluateBadges_GameWithoutScheduledEnd_EarnsNoFinalHour()
    {
        var game = CreateGame();

        Assert.Empty(RevengeRules.EvaluateBadges(game, [Tag(OtherId, TargetId, Now.AddDays(-1))], PlayerId, TargetId, Now));
    }

    [Fact]
    public void EvaluateBadges_ThirdConfirmedTagWithinTwentyFourHours_EarnsHatTrick()
    {
        var game = CreateGame();
        var tags = new[]
        {
            Tag(PlayerId, TargetId, Now.AddHours(-23)),
            Tag(PlayerId, TargetId, Now.AddHours(-1)),
            Tag(OtherId, TargetId, Now.AddHours(-1))
        };

        Assert.Equal([BadgeType.HatTrick], RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now));
    }

    [Fact]
    public void EvaluateBadges_ThirdConfirmedTagButFirstOneExactlyTwentyFourHoursAgo_EarnsNoHatTrick()
    {
        var game = CreateGame();
        var tags = new[]
        {
            Tag(PlayerId, TargetId, Now.AddHours(-24)),
            Tag(PlayerId, TargetId, Now.AddHours(-1))
        };

        Assert.Empty(RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now));
    }

    [Fact]
    public void EvaluateBadges_FourthConfirmedTagWithinWindow_EarnsNoSecondHatTrick()
    {
        var game = CreateGame();
        var tags = new[]
        {
            Tag(PlayerId, TargetId, Now.AddHours(-3)),
            Tag(PlayerId, TargetId, Now.AddHours(-2)),
            Tag(PlayerId, TargetId, Now.AddHours(-1))
        };

        Assert.Empty(RevengeRules.EvaluateBadges(game, tags, PlayerId, TargetId, Now));
    }

    // ── Grudge freshness ─────────────────────────────────────────────────

    [Fact]
    public void FindFreshGrudge_NeverCompletedAnAssignment_OffersMostRecentTagger()
    {
        var older = Tag(OtherId, PlayerId, Now.AddHours(-5));
        var latest = Tag(TargetId, PlayerId, Now.AddHours(-1));

        var grudge = RevengeRules.FindFreshGrudge([older, latest], PlayerId);

        Assert.Equal(latest, grudge);
    }

    [Fact]
    public void FindFreshGrudge_TaggedWhileHoldingTheAssignment_ThatLaterCompleted_IsFresh()
    {
        // The hunter's assignment was assigned at -3h, the tag on the hunter landed at -2h, and the
        // hunter resolved the assignment at -1h: the tag still deserves the revenge question.
        var tag = Tag(TargetId, PlayerId, Now.AddHours(-2));
        var ownTag = Tag(PlayerId, OtherId, Now.AddHours(-1), assignmentAssignedAt: Now.AddHours(-3));
        var tags = new[] { tag, ownTag };

        Assert.Equal(tag, RevengeRules.FindFreshGrudge(tags, PlayerId));
    }

    [Fact]
    public void FindFreshGrudge_TaggedWhileUnassigned_AfterLastCompletedAssignment_IsFresh()
    {
        var tag = Tag(TargetId, PlayerId, Now.AddHours(-2));
        var ownTag = Tag(PlayerId, OtherId, Now.AddHours(-5));
        var tags = new[] { tag, ownTag };

        Assert.Equal(tag, RevengeRules.FindFreshGrudge(tags, PlayerId));
    }

    [Fact]
    public void FindFreshGrudge_TaggedBeforeLastCompletedAssignmentWasAssigned_IsNotFresh()
    {
        // The tag landed at -5h; the hunter then received an assignment at -3h and resolved it at -1h,
        // so they already had their chance to act on it.
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-5)),
            Tag(PlayerId, OtherId, Now.AddHours(-1), assignmentAssignedAt: Now.AddHours(-3))
        };

        Assert.Null(RevengeRules.FindFreshGrudge(tags, PlayerId));
    }

    [Fact]
    public void FindFreshGrudge_DeniedTagCountsAsCompletedAssignment()
    {
        var tags = new[]
        {
            Tag(TargetId, PlayerId, Now.AddHours(-5)),
            Tag(PlayerId, OtherId, Now.AddHours(-1), TagStatus.Denied, Now.AddHours(-3))
        };

        Assert.Null(RevengeRules.FindFreshGrudge(tags, PlayerId));
    }

    [Fact]
    public void FindFreshGrudge_TagExactlyWhenAssignmentWasAssigned_IsNotFresh()
    {
        var assignedAt = Now.AddHours(-3);
        var tag = Tag(TargetId, PlayerId, assignedAt);
        var tags = new[] { tag, Tag(PlayerId, OtherId, Now.AddHours(-1), assignmentAssignedAt: assignedAt) };

        // The grudge must be newer than the assignment; the same instant does not count.
        Assert.Null(RevengeRules.FindFreshGrudge(tags, PlayerId));
    }

    [Fact]
    public void FindFreshGrudge_NeverTagged_ReturnsNull()
    {
        Assert.Null(RevengeRules.FindFreshGrudge([], PlayerId));
    }

    // ── Most recent completed assignment ─────────────────────────────────

    [Fact]
    public void FindMostRecentCompletedAssignment_NeverCompleted_ReturnsNull()
    {
        Assert.Null(RevengeRules.FindMostRecentCompletedAssignment([], PlayerId));

        // Tags where the player was the target, not the hunter, do not count.
        var onlyIncoming = new[] { Tag(OtherId, PlayerId, Now.AddHours(-1)) };
        Assert.Null(RevengeRules.FindMostRecentCompletedAssignment(onlyIncoming, PlayerId));
    }

    [Fact]
    public void FindMostRecentCompletedAssignment_ReturnsMostRecentAndReflectsRevenge()
    {
        var revenge = Tag(PlayerId, OtherId, Now.AddHours(-3), isRevenge: true);
        var normal = Tag(PlayerId, TargetId, Now.AddHours(-1));

        var mostRecent = RevengeRules.FindMostRecentCompletedAssignment([revenge, normal], PlayerId);

        Assert.Equal(normal, mostRecent);
        Assert.False(mostRecent!.IsRevenge);
    }

    [Fact]
    public void FindMostRecentCompletedAssignment_DeniedTagCounts()
    {
        var deniedRevenge = Tag(PlayerId, OtherId, Now.AddHours(-2), TagStatus.Denied, isRevenge: true);
        var confirmedNormal = Tag(PlayerId, TargetId, Now.AddHours(-3));

        var mostRecent = RevengeRules.FindMostRecentCompletedAssignment([deniedRevenge, confirmedNormal], PlayerId);

        Assert.Equal(deniedRevenge, mostRecent);
        Assert.True(mostRecent!.IsRevenge);
    }

    // ── Outstanding grudges ──────────────────────────────────────────────

    [Fact]
    public void FindOutstandingGrudges_NeverTaggedBack_IsOutstanding()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0) };
        var tags = new[] { Tag(OtherId, PlayerId, Now.AddHours(-1)) };

        var grudges = RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId);

        Assert.Equal([OtherId], grudges.Select(grudge => grudge.TaggerId));
        Assert.Equal(Now.AddHours(-1), grudges[0].LastTaggedAt);
    }

    [Fact]
    public void FindOutstandingGrudges_SettledGrudge_IsExcluded()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0) };
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddHours(-5)),
            Tag(PlayerId, OtherId, Now.AddHours(-4))
        };

        Assert.Empty(RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId));
    }

    [Fact]
    public void FindOutstandingGrudges_ReturnsOnlyUnsettledTaggers()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0), Membership(TargetId, 0) };
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddHours(-6)),
            Tag(TargetId, PlayerId, Now.AddHours(-3)),
            Tag(PlayerId, TargetId, Now.AddHours(-2))
        };

        var grudges = RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId);

        Assert.Equal([OtherId], grudges.Select(grudge => grudge.TaggerId));
    }

    [Fact]
    public void FindOutstandingGrudges_MutualTagsAtTheSameInstant_IsSettled()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0) };
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddHours(-1)),
            Tag(PlayerId, OtherId, Now.AddHours(-1))
        };

        Assert.Empty(RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId));
    }

    [Fact]
    public void FindOutstandingGrudges_TaggerWhoRetaggedAfterBeingSettled_IsOutstandingAgain()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0) };
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddHours(-5)),
            Tag(PlayerId, OtherId, Now.AddHours(-4)),
            Tag(OtherId, PlayerId, Now.AddHours(-1))
        };

        var grudges = RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId);

        Assert.Equal([OtherId], grudges.Select(grudge => grudge.TaggerId));
        Assert.Equal(Now.AddHours(-1), grudges[0].LastTaggedAt);
    }

    [Fact]
    public void FindOutstandingGrudges_OrdersByMostRecentTag()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0), Membership(TargetId, 0) };
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddHours(-5)),
            Tag(TargetId, PlayerId, Now.AddHours(-1))
        };

        var grudges = RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId);

        Assert.Equal([TargetId, OtherId], grudges.Select(grudge => grudge.TaggerId));
        Assert.Equal(Now.AddHours(-1), grudges[0].LastTaggedAt);
        Assert.Equal(Now.AddHours(-5), grudges[1].LastTaggedAt);
    }

    [Fact]
    public void FindOutstandingGrudges_ExcludesInactiveOrNonParticipatingTaggers()
    {
        var inactive = Membership(OtherId, 0);
        inactive.Deactivate();
        var spectator = Membership(TargetId, 0);
        spectator.SetParticipating(false);
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), inactive, spectator };
        var tags = new[]
        {
            Tag(OtherId, PlayerId, Now.AddHours(-1)),
            Tag(TargetId, PlayerId, Now.AddHours(-2))
        };

        Assert.Empty(RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId));
    }

    [Fact]
    public void FindOutstandingGrudges_DeniedTag_IsIgnored()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0), Membership(OtherId, 0) };
        var tags = new[] { Tag(OtherId, PlayerId, Now.AddHours(-1), TagStatus.Denied) };

        Assert.Empty(RevengeRules.FindOutstandingGrudges(tags, memberships, PlayerId));
    }

    [Fact]
    public void FindOutstandingGrudges_NoTags_ReturnsEmpty()
    {
        var memberships = new List<GamePlayer> { Membership(PlayerId, 0) };

        Assert.Empty(RevengeRules.FindOutstandingGrudges([], memberships, PlayerId));
    }

    // ── Behind episodes ──────────────────────────────────────────────────

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void ShouldNotifyBehind_OnlyWhenEnteringABehindEpisode(bool isBehind, bool notified, bool expected)
    {
        Assert.Equal(expected, RevengeRules.ShouldNotifyBehind(isBehind, notified ? Now : null));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public void HasBehindEpisodeEnded_OnlyWhenLeavingANotifiedBehindEpisode(bool isBehind, bool notified, bool expected)
    {
        Assert.Equal(expected, RevengeRules.HasBehindEpisodeEnded(isBehind, notified ? Now : null));
    }
}
