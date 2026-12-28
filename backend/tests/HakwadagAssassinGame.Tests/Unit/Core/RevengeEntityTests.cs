using System.Text.Json;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Infrastructure.Persistence.Json;

namespace HakwadagAssassinGame.Tests.Unit.Core;

/// <summary> Covers the entity changes for the comeback, revenge and badge mechanics, including their persisted JSON shape. </summary>
public sealed class RevengeEntityTests
{
    private static readonly Guid GameId = Guid.NewGuid();
    private static readonly Guid HunterId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();

    // ── Game settings ────────────────────────────────────────────────────

    [Fact]
    public void Game_Create_UsesDefaultComebackAndRevengeSettings()
    {
        var game = Game.Create("Test", "CODE", null, 10, 100);

        Assert.Equal(2, game.ComebackThresholdTags);
        Assert.Equal(50, game.ComebackBonusPoints);
        Assert.Equal(12, game.ComebackWindowHours);
        Assert.Equal(50, game.RevengeBonusPoints);
        Assert.Equal(24, game.GrudgeOfferExpiryHours);
        Assert.Equal(2, game.FinalStretchHours);
    }

    [Fact]
    public void Game_Create_StoresCustomComebackAndRevengeSettings()
    {
        var game = Game.Create(
            "Test",
            "CODE",
            null,
            10,
            100,
            comebackThresholdTags: 3,
            comebackBonusPoints: 75,
            comebackWindowHours: 6,
            revengeBonusPoints: 25,
            grudgeOfferExpiryHours: 12,
            finalStretchHours: 1);

        Assert.Equal(3, game.ComebackThresholdTags);
        Assert.Equal(75, game.ComebackBonusPoints);
        Assert.Equal(6, game.ComebackWindowHours);
        Assert.Equal(25, game.RevengeBonusPoints);
        Assert.Equal(12, game.GrudgeOfferExpiryHours);
        Assert.Equal(1, game.FinalStretchHours);
    }

    [Theory]
    [InlineData(0, 50, 12, 50, 24, 2)]
    [InlineData(2, -1, 12, 50, 24, 2)]
    [InlineData(2, 50, 0, 50, 24, 2)]
    [InlineData(2, 50, 12, -1, 24, 2)]
    [InlineData(2, 50, 12, 50, 0, 2)]
    [InlineData(2, 50, 12, 50, 24, 0)]
    public void Game_Create_WithOutOfRangeSettings_Throws(
        int comebackThresholdTags,
        int comebackBonusPoints,
        int comebackWindowHours,
        int revengeBonusPoints,
        int grudgeOfferExpiryHours,
        int finalStretchHours)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Game.Create(
            "Test",
            "CODE",
            null,
            10,
            100,
            comebackThresholdTags: comebackThresholdTags,
            comebackBonusPoints: comebackBonusPoints,
            comebackWindowHours: comebackWindowHours,
            revengeBonusPoints: revengeBonusPoints,
            grudgeOfferExpiryHours: grudgeOfferExpiryHours,
            finalStretchHours: finalStretchHours));
    }

    [Fact]
    public void Game_JsonRoundTrip_PreservesComebackAndRevengeSettings()
    {
        var game = Game.Create("Test", "CODE", null, 10, 100, revengeBonusPoints: 25);

        var restored = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(game, GameJsonContext.Default.Game),
            GameJsonContext.Default.Game);

        Assert.NotNull(restored);
        Assert.Equal(25, restored.RevengeBonusPoints);
        Assert.Equal(2, restored.ComebackThresholdTags);
    }

    [Fact]
    public void Game_DeserializedFromPersistedJsonWithoutNewSettings_UsesDefaults()
    {
        const string json = """
            {"id":"00000000-0000-0000-0000-000000000001","name":"Test","inviteCode":"CODE","status":1,
             "createdAt":"2026-06-15T12:00:00Z","maxPlayers":10,"basePointsPerTag":100,"conditionBonuses":{},
             "confirmationTimeout":"00:15:00","assignmentCooldownMinutes":30,"maxRerollsPerPlayer":2,"safeTimeBlocks":[]}
            """;

        var game = JsonSerializer.Deserialize(json, GameJsonContext.Default.Game);

        Assert.NotNull(game);
        Assert.Equal(2, game.ComebackThresholdTags);
        Assert.Equal(50, game.ComebackBonusPoints);
        Assert.Equal(12, game.ComebackWindowHours);
        Assert.Equal(50, game.RevengeBonusPoints);
        Assert.Equal(24, game.GrudgeOfferExpiryHours);
        Assert.Equal(2, game.FinalStretchHours);
    }

    // ── GamePlayer ───────────────────────────────────────────────────────

    [Fact]
    public void GamePlayer_AwardBadges_AppendsEachTypeOnce()
    {
        var membership = GamePlayer.Create(GameId, HunterId);
        var awardedAt = DateTimeOffset.UtcNow;

        membership.AwardBadges([BadgeType.FirstBlood, BadgeType.FinalHour, BadgeType.FirstBlood], awardedAt, TargetId);

        Assert.Equal(
            [BadgeType.FirstBlood, BadgeType.FinalHour],
            membership.Badges.Select(badge => badge.Type));
        Assert.All(membership.Badges, badge => Assert.Equal(TargetId, badge.RelatedPlayerId));
        Assert.All(membership.Badges, badge => Assert.Equal(awardedAt, badge.AwardedAt));
    }

    [Fact]
    public void GamePlayer_BehindNotified_TracksEpisodes()
    {
        var membership = GamePlayer.Create(GameId, HunterId);
        var notifiedAt = DateTimeOffset.UtcNow;

        membership.MarkBehindNotified(notifiedAt);

        Assert.Equal(notifiedAt, membership.BehindNotifiedAt);
        membership.ClearBehindNotified();
        Assert.Null(membership.BehindNotifiedAt);
    }

    [Fact]
    public void GamePlayer_GrudgeOffer_CanBeSetAndCleared()
    {
        var membership = GamePlayer.Create(GameId, HunterId);
        var offeredAt = DateTimeOffset.UtcNow;
        var offer = new GrudgeOffer([TargetId], offeredAt, offeredAt.AddHours(24));

        membership.SetGrudgeOffer(offer);
        Assert.Equal([TargetId], membership.GrudgeOffer!.CandidatePlayerIds);
        Assert.Equal(offeredAt, membership.GrudgeOffer.OfferedAt);

        membership.ClearGrudgeOffer();
        Assert.Null(membership.GrudgeOffer);
    }

    [Fact]
    public void GamePlayer_JsonRoundTrip_PreservesBadgesBehindFlagAndOffer()
    {
        var membership = GamePlayer.Create(GameId, HunterId);
        var awardedAt = DateTimeOffset.UtcNow;
        membership.AwardBadges([BadgeType.Vendetta], awardedAt, TargetId);
        membership.MarkBehindNotified(awardedAt);
        var offer = new GrudgeOffer([TargetId, HunterId], awardedAt, awardedAt.AddHours(24));
        membership.SetGrudgeOffer(offer);

        var restored = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(membership, GameJsonContext.Default.GamePlayer),
            GameJsonContext.Default.GamePlayer);

        Assert.NotNull(restored);
        Assert.Equal([BadgeType.Vendetta], restored.Badges.Select(badge => badge.Type));
        Assert.Equal(TargetId, restored.Badges[0].RelatedPlayerId);
        Assert.Equal(awardedAt, restored.BehindNotifiedAt);
        Assert.NotNull(restored.GrudgeOffer);
        Assert.Equal([TargetId, HunterId], restored.GrudgeOffer.CandidatePlayerIds);
        Assert.Equal(awardedAt, restored.GrudgeOffer.OfferedAt);
        Assert.Equal(awardedAt.AddHours(24), restored.GrudgeOffer.ExpiresAt);
    }

    [Fact]
    public void GrudgeOffer_LegacySingleTaggerJson_DeserializesToSingleCandidate()
    {
        const string json = """
            {"taggerPlayerId":"00000000-0000-0000-0000-0000000000aa","offeredAt":"2026-06-15T12:00:00Z","expiresAt":"2026-06-16T12:00:00Z"}
            """;

        var offer = JsonSerializer.Deserialize(json, GameJsonContext.Default.GrudgeOffer);

        Assert.NotNull(offer);
        Assert.Equal([Guid.Parse("00000000-0000-0000-0000-0000000000aa")], offer.CandidatePlayerIds);
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero), offer.OfferedAt);
        Assert.Equal(new DateTimeOffset(2026, 6, 16, 12, 0, 0, TimeSpan.Zero), offer.ExpiresAt);
    }

    [Fact]
    public void GamePlayer_DeserializedFromPersistedJsonWithoutNewFields_HasNoBadgesOrOffer()
    {
        const string json = """
            {"gameId":"00000000-0000-0000-0000-000000000001","playerId":"00000000-0000-0000-0000-000000000002",
             "role":1,"score":150,"isActive":true,"isParticipating":true,"rerollsUsed":1}
            """;

        var membership = JsonSerializer.Deserialize(json, GameJsonContext.Default.GamePlayer);

        Assert.NotNull(membership);
        Assert.Empty(membership.Badges);
        Assert.Null(membership.BehindNotifiedAt);
        Assert.Null(membership.GrudgeOffer);
        Assert.Equal(150, membership.Score);
    }

    // ── Assignment ───────────────────────────────────────────────────────

    [Fact]
    public void Assignment_Create_DefaultsToNormalAssignment()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]);

        Assert.False(assignment.IsRevenge);
    }

    [Fact]
    public void Assignment_SwitchToRevenge_RetargetsAndRegeneratesConditions()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]);
        var originalConditionId = assignment.Conditions[0].Id;
        var revengeTarget = Guid.NewGuid();
        var conditions = new List<Condition> { AloneCondition.Create(), WithXPeopleCondition.Create(2) };

        assignment.SwitchToRevenge(revengeTarget, conditions);

        Assert.True(assignment.IsRevenge);
        Assert.Equal(revengeTarget, assignment.TargetId);
        Assert.Equal(2, assignment.Conditions.Count);
        Assert.NotEqual(originalConditionId, assignment.Conditions[0].Id);
    }

    [Fact]
    public void Assignment_SwitchToRevenge_OnRevengeAssignment_Throws()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()], isRevenge: true);

        Assert.Throws<InvalidOperationException>(() => assignment.SwitchToRevenge(Guid.NewGuid(), [AloneCondition.Create()]));
    }

    [Fact]
    public void Assignment_SwitchToRevenge_OnCompletedAssignment_Throws()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]);
        assignment.Complete();

        Assert.Throws<InvalidOperationException>(() => assignment.SwitchToRevenge(Guid.NewGuid(), [AloneCondition.Create()]));
    }

    [Fact]
    public void Assignment_SwitchToRevenge_ToSelf_Throws()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]);

        Assert.Throws<ArgumentException>(() => assignment.SwitchToRevenge(HunterId, [AloneCondition.Create()]));
    }

    [Fact]
    public void Assignment_ConvertToNormal_RetargetsAndClearsRevenge()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()], isRevenge: true);
        var normalTarget = Guid.NewGuid();

        assignment.ConvertToNormal(normalTarget, [AloneCondition.Create()]);

        Assert.False(assignment.IsRevenge);
        Assert.Equal(normalTarget, assignment.TargetId);
    }

    [Fact]
    public void Assignment_JsonRoundTrip_PreservesIsRevenge()
    {
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()], isRevenge: true);

        var restored = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(assignment, GameJsonContext.Default.Assignment),
            GameJsonContext.Default.Assignment);

        Assert.NotNull(restored);
        Assert.True(restored.IsRevenge);
    }

    [Fact]
    public void Assignment_DeserializedFromPersistedJsonWithoutIsRevenge_IsNormal()
    {
        const string json = """
            {"id":"00000000-0000-0000-0000-000000000001","gameId":"00000000-0000-0000-0000-000000000002",
             "hunterId":"00000000-0000-0000-0000-000000000003","targetId":"00000000-0000-0000-0000-000000000004",
             "assignedAt":"2026-06-15T12:00:00Z","status":0,
             "conditions":[{"$type":"alone","id":"00000000-0000-0000-0000-000000000005","type":1}]}
            """;

        var assignment = JsonSerializer.Deserialize(json, GameJsonContext.Default.Assignment);

        Assert.NotNull(assignment);
        Assert.False(assignment.IsRevenge);
    }

    // ── TagSubmission ────────────────────────────────────────────────────

    [Fact]
    public void TagSubmission_BonusPoints_DefaultsToZeroAndIsPersisted()
    {
        var submission = TagSubmission.Create(Guid.NewGuid(), HunterId, TargetId, Guid.NewGuid());
        Assert.Equal(0, submission.BonusPoints);

        submission.SetBonusPoints(100);

        var restored = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(submission, GameJsonContext.Default.TagSubmission),
            GameJsonContext.Default.TagSubmission);

        Assert.NotNull(restored);
        Assert.Equal(100, restored.BonusPoints);
    }

    [Fact]
    public void TagSubmission_SetBonusPoints_Negative_Throws()
    {
        var submission = TagSubmission.Create(Guid.NewGuid(), HunterId, TargetId, Guid.NewGuid());

        Assert.Throws<ArgumentOutOfRangeException>(() => submission.SetBonusPoints(-1));
    }
}
