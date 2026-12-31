using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Unit.Core;

public sealed class GameTests
{
    private static readonly DateTimeOffset DefaultEndAt = DateTimeOffset.UtcNow.AddDays(7);

    // ── Constructor / Create validation ────────────────────────────────────

    [Fact]
    public void Create_NullName_ThrowsArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            Game.Create(null!, "CODE", DefaultEndAt, 4, 10));
        Assert.Contains("name", ex.Message);
    }

    [Fact]
    public void Create_EmptyName_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Game.Create("", "CODE", DefaultEndAt, 4, 10));
        Assert.Contains("name", ex.Message);
    }

    [Fact]
    public void Create_WhitespaceName_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Game.Create("   ", "CODE", DefaultEndAt, 4, 10));
        Assert.Contains("name", ex.Message);
    }

    [Fact]
    public void Create_NullInviteCode_ThrowsArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            Game.Create("TestGame", null!, DefaultEndAt, 4, 10));
        Assert.Contains("inviteCode", ex.Message);
    }

    [Fact]
    public void Create_EmptyInviteCode_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Game.Create("TestGame", "", DefaultEndAt, 4, 10));
        Assert.Contains("inviteCode", ex.Message);
    }

    [Fact]
    public void Create_MaxPlayersLessThan2_ThrowsArgumentOutOfRangeException()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("TestGame", "CODE", DefaultEndAt, 1, 10));
        Assert.Contains("maxPlayers", ex.Message);
    }

    [Fact]
    public void Create_NegativeBasePointsPerTag_ThrowsArgumentOutOfRangeException()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("TestGame", "CODE", DefaultEndAt, 4, -1));
        Assert.Contains("basePointsPerTag", ex.Message);
    }

    [Fact]
    public void Create_ZeroConfirmationTimeout_ThrowsArgumentOutOfRangeException()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("TestGame", "CODE", DefaultEndAt, 4, 10,
                confirmationTimeout: TimeSpan.Zero));
        Assert.Contains("confirmationTimeout", ex.Message);
    }

    [Fact]
    public void Create_NegativeConfirmationTimeout_ThrowsArgumentOutOfRangeException()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("TestGame", "CODE", DefaultEndAt, 4, 10,
                confirmationTimeout: TimeSpan.FromMinutes(-1)));
        Assert.Contains("confirmationTimeout", ex.Message);
    }

    [Fact]
    public void Create_NegativeConditionBonus_ThrowsArgumentOutOfRangeException()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("TestGame", "CODE", DefaultEndAt, 4, 10,
                conditionBonuses: new Dictionary<ConditionType, int>
                {
                    { ConditionType.Alone, -5 }
                }));
        Assert.Contains("conditionBonuses", ex.Message);
    }

    [Fact]
    public void Create_ValidInputs_SetsPropertiesCorrectly()
    {
        var now = DateTimeOffset.UtcNow;
        var gameId = Guid.NewGuid();
        var endAt = now.AddDays(3);
        var bonuses = new Dictionary<ConditionType, int> { { ConditionType.Alone, 15 } };
        var safeBlocks = new List<SafeTimeBlock>
        {
            SafeTimeBlock.Create(
                new DateTimeOffset(2025, 6, 15, 22, 0, 0, TimeSpan.FromHours(2)),
                new DateTimeOffset(2025, 6, 15, 6, 0, 0, TimeSpan.FromHours(2)))
        };

        var game = Game.Create(
            "My Game", "XYZ123", endAt, 6, 20,
            conditionBonuses: bonuses,
            confirmationTimeout: TimeSpan.FromMinutes(10),
            safeTimeBlocks: safeBlocks,
            id: gameId,
            createdAt: now);

        Assert.Equal(gameId, game.Id);
        Assert.Equal("My Game", game.Name);
        Assert.Equal("XYZ123", game.InviteCode);
        Assert.Equal(GameStatus.NotStarted, game.Status);
        Assert.Equal(now, game.CreatedAt);
        Assert.Equal(endAt, game.ScheduledEndAt);
        Assert.Null(game.EndedAt);
        Assert.Equal(6, game.MaxPlayers);
        Assert.Equal(20, game.BasePointsPerTag);
        Assert.Equal(TimeSpan.FromMinutes(10), game.ConfirmationTimeout);
        Assert.Single(game.SafeTimeBlocks);
        Assert.Single(game.ConditionBonuses);
        Assert.Equal(15, game.ConditionBonuses[ConditionType.Alone]);
    }

    [Fact]
    public void Create_NullBonuses_DefaultsToEmptyDictionary()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, conditionBonuses: null);
        Assert.NotNull(game.ConditionBonuses);
        Assert.Empty(game.ConditionBonuses);
    }

    [Fact]
    public void Create_NullSafeTimeBlocks_DefaultsToEmptyList()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, safeTimeBlocks: null);
        Assert.NotNull(game.SafeTimeBlocks);
        Assert.Empty(game.SafeTimeBlocks);
    }

    [Fact]
    public void Create_DefaultMaxRerollsPerPlayer_IsTwo()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        Assert.Equal(2, game.MaxRerollsPerPlayer);
    }

    [Fact]
    public void Create_CustomMaxRerollsPerPlayer_StoresValue()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, maxRerollsPerPlayer: 5);

        Assert.Equal(5, game.MaxRerollsPerPlayer);
    }

    [Fact]
    public void Create_NegativeMaxRerollsPerPlayer_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("Test", "CODE", DefaultEndAt, 4, 10, maxRerollsPerPlayer: -1));
    }

    [Fact]
    public void Create_NullConfirmationTimeout_DefaultsToFiveMinutes()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        Assert.Equal(TimeSpan.FromMinutes(5), game.ConfirmationTimeout);
    }

    [Fact]
    public void Create_DefaultId_IsNotEmpty()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        Assert.NotEqual(Guid.Empty, game.Id);
    }

    [Fact]
    public void Create_DefaultCreatedAt_IsUtcNow()
    {
        var before = DateTimeOffset.UtcNow;
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        var after = DateTimeOffset.UtcNow;
        Assert.InRange(game.CreatedAt, before, after);
    }

    // ── Start ──────────────────────────────────────────────────────────────

    [Fact]
    public void Start_NotStarted_TransitionsToActive()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();
        Assert.Equal(GameStatus.Active, game.Status);
    }

    [Fact]
    public void Start_AlreadyActive_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<InvalidOperationException>(() => game.Start());
        Assert.Contains("not started", ex.Message);
    }

    [Fact]
    public void Start_AlreadyEnded_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.End();

        var ex = Assert.Throws<InvalidOperationException>(() => game.Start());
        Assert.Contains("not started", ex.Message);
    }

    // ── End ────────────────────────────────────────────────────────────────

    [Fact]
    public void End_NotStarted_SetsEndedAndStatus()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        var endedAt = DateTimeOffset.UtcNow.AddHours(1);

        game.End(endedAt);

        Assert.Equal(GameStatus.Ended, game.Status);
        Assert.Equal(endedAt, game.EndedAt);
    }

    [Fact]
    public void End_Active_SetsEndedAndStatus()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();
        var endedAt = DateTimeOffset.UtcNow.AddHours(2);

        game.End(endedAt);

        Assert.Equal(GameStatus.Ended, game.Status);
        Assert.Equal(endedAt, game.EndedAt);
    }

    [Fact]
    public void End_AlreadyEnded_IsIdempotent()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        var endedAt = DateTimeOffset.UtcNow;
        game.End(endedAt);

        game.End(DateTimeOffset.UtcNow.AddHours(1)); // second call

        Assert.Equal(GameStatus.Ended, game.Status);
        Assert.Equal(endedAt, game.EndedAt); // unchanged
    }

    [Fact]
    public void End_NoEndedAtProvided_UsesUtcNow()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        var before = DateTimeOffset.UtcNow;

        game.End();

        var after = DateTimeOffset.UtcNow;
        Assert.Equal(GameStatus.Ended, game.Status);
        Assert.NotNull(game.EndedAt);
        Assert.InRange(game.EndedAt!.Value, before, after);
    }

    // ── SetScheduledEnd ───────────────────────────────────────────────────

    [Fact]
    public void SetScheduledEnd_NotStarted_ChangesScheduledEndAt()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        var newEnd = DateTimeOffset.UtcNow.AddDays(10);

        game.SetScheduledEnd(newEnd);

        Assert.Equal(newEnd, game.ScheduledEndAt);
    }

    [Fact]
    public void SetScheduledEnd_NotStarted_NullClearsScheduledEndAt()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        game.SetScheduledEnd(null);

        Assert.Null(game.ScheduledEndAt);
    }

    [Fact]
    public void SetScheduledEnd_Active_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            game.SetScheduledEnd(DateTimeOffset.UtcNow.AddDays(1)));
        Assert.Contains("before the game starts", ex.Message);
    }

    // ── ExtendTime ────────────────────────────────────────────────────────

    [Fact]
    public void ExtendTime_Active_AddsToScheduledEndAt()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();
        var original = game.ScheduledEndAt!.Value;

        game.ExtendTime(TimeSpan.FromHours(1));

        Assert.Equal(original.AddHours(1), game.ScheduledEndAt);
    }

    [Fact]
    public void ExtendTime_NotStarted_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            game.ExtendTime(TimeSpan.FromHours(1)));
        Assert.Contains("active", ex.Message);
    }

    [Fact]
    public void ExtendTime_ZeroExtension_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.ExtendTime(TimeSpan.Zero));
        Assert.Contains("extension", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExtendTime_NegativeExtension_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.ExtendTime(TimeSpan.FromMinutes(-5)));
        Assert.Contains("extension", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExtendTime_NullScheduledEndAt_UsesUtcNowAsBase()
    {
        var game = Game.Create("Test", "CODE", (DateTimeOffset?)null, 4, 10);
        game.Start();
        var before = DateTimeOffset.UtcNow;

        game.ExtendTime(TimeSpan.FromHours(1));

        var after = DateTimeOffset.UtcNow;
        Assert.NotNull(game.ScheduledEndAt);
        Assert.InRange(game.ScheduledEndAt!.Value, before.AddHours(1), after.AddHours(1));
    }

    // ── UpdateConfirmationTimeout ─────────────────────────────────────────

    [Fact]
    public void UpdateConfirmationTimeout_Active_UpdatesTimeout()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        game.UpdateConfirmationTimeout(TimeSpan.FromMinutes(20));

        Assert.Equal(TimeSpan.FromMinutes(20), game.ConfirmationTimeout);
    }

    [Fact]
    public void UpdateConfirmationTimeout_NotStarted_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            game.UpdateConfirmationTimeout(TimeSpan.FromMinutes(20)));
        Assert.Contains("active", ex.Message);
    }

    [Fact]
    public void UpdateConfirmationTimeout_NonPositive_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.UpdateConfirmationTimeout(TimeSpan.Zero));
        Assert.Contains("timeout", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ── UpdateAssignmentCooldown ──────────────────────────────────────────

    [Fact]
    public void UpdateAssignmentCooldown_Active_UpdatesCooldown()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        game.UpdateAssignmentCooldown(15);

        Assert.Equal(15, game.AssignmentCooldownMinutes);
    }

    [Fact]
    public void UpdateAssignmentCooldown_NotStarted_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            game.UpdateAssignmentCooldown(15));
        Assert.Contains("active", ex.Message);
    }

    [Fact]
    public void UpdateAssignmentCooldown_NegativeMinutes_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.UpdateAssignmentCooldown(-5));
        Assert.Contains("cooldown", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ── SafeTimeBlocks defensive copy ──────────────────────────────────────

    [Fact]
    public void SafeTimeBlocks_ExternalMutation_DoesNotAffectGame()
    {
        var blocks = new List<SafeTimeBlock>
        {
            SafeTimeBlock.Create(
                new DateTimeOffset(2025, 6, 15, 22, 0, 0, TimeSpan.FromHours(2)),
                new DateTimeOffset(2025, 6, 15, 6, 0, 0, TimeSpan.FromHours(2)))
        };
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, safeTimeBlocks: blocks);

        blocks.Clear(); // mutate original list

        Assert.Single(game.SafeTimeBlocks);
    }

    [Fact]
    public void SafeTimeBlocks_GetterReturnsOriginalList_CanMutate()
    {
        var blocks = new List<SafeTimeBlock>
        {
            SafeTimeBlock.Create(
                new DateTimeOffset(2025, 6, 15, 22, 0, 0, TimeSpan.FromHours(2)),
                new DateTimeOffset(2025, 6, 15, 6, 0, 0, TimeSpan.FromHours(2)))
        };
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, safeTimeBlocks: blocks);

        var internalList = game.SafeTimeBlocks;
        Assert.Single(internalList);

        // If the consumer clears it, the game's list is affected (same reference).
        // This is intentional — the defensive copy is on input, not output.
        // Verify it's the same reference.
        internalList.Clear();
        Assert.Empty(game.SafeTimeBlocks);
    }

    // ── ConditionBonuses defensive copy ────────────────────────────────────

    [Fact]
    public void ConditionBonuses_ExternalMutation_DoesNotAffectGame()
    {
        var bonuses = new Dictionary<ConditionType, int> { { ConditionType.Alone, 10 } };
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, conditionBonuses: bonuses);

        bonuses.Clear(); // mutate original

        Assert.Single(game.ConditionBonuses);
    }

    [Fact]
    public void ConditionBonuses_NegativeValueInConstructor_Throws()
    {
        var bonuses = new Dictionary<ConditionType, int> { { ConditionType.Alone, -1 } };
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Game.Create("Test", "CODE", DefaultEndAt, 4, 10, conditionBonuses: bonuses));
        Assert.Contains("conditionBonuses", ex.Message);
    }

    // ── JSON Constructor ───────────────────────────────────────────────────

    [Fact]
    public void Constructor_WithJsonConstructor_SetsStatusToNotStarted()
    {
        var game = new Game(
            Guid.NewGuid(), "Test", "CODE", GameStatus.NotStarted, DateTimeOffset.UtcNow,
            DefaultEndAt, null, 4, 10, null, TimeSpan.FromMinutes(5), 30, null);
        Assert.Equal(GameStatus.NotStarted, game.Status);
        Assert.Equal(2, game.MaxRerollsPerPlayer);
    }

    [Fact]
    public void Deserialize_LegacyGameWithoutRerollLimit_DefaultsToTwo()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            Id = Guid.NewGuid(),
            Name = "Legacy",
            InviteCode = "CODE",
            Status = GameStatus.Active,
            CreatedAt = DateTimeOffset.UtcNow,
            ScheduledEndAt = (DateTimeOffset?)null,
            EndedAt = (DateTimeOffset?)null,
            MaxPlayers = 10,
            BasePointsPerTag = 100,
            ConditionBonuses = new Dictionary<ConditionType, int>(),
            ConfirmationTimeout = TimeSpan.FromMinutes(5),
            AssignmentCooldownMinutes = 30,
            SafeTimeBlocks = new List<SafeTimeBlock>(),
        });

        var game = System.Text.Json.JsonSerializer.Deserialize<Game>(json);

        Assert.NotNull(game);
        Assert.Equal(2, game!.MaxRerollsPerPlayer);
    }

    [Fact]
    public void Create_DefaultsAssignmentCooldownTo30Minutes()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        Assert.Equal(30, game.AssignmentCooldownMinutes);
    }

    [Fact]
    public void Create_OverridesAssignmentCooldown()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10, assignmentCooldownMinutes: 10);

        Assert.Equal(10, game.AssignmentCooldownMinutes);
    }

    [Fact]
    public void Constructor_NegativeAssignmentCooldown_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Game(
                Guid.NewGuid(), "Test", "CODE", GameStatus.NotStarted, DateTimeOffset.UtcNow,
                DefaultEndAt, null, 4, 10, null, TimeSpan.FromMinutes(5), -1, null));
    }

    // ── UpdatePreStartSettings ─────────────────────────────────────────────

    [Fact]
    public void UpdatePreStartSettings_NotStarted_AppliesProvidedFields()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        game.UpdatePreStartSettings(
            currentPlayerCount: 2,
            maxPlayers: 8,
            basePointsPerTag: 25,
            confirmationTimeout: TimeSpan.FromMinutes(12),
            assignmentCooldownMinutes: 15,
            maxRerollsPerPlayer: 4,
            comebackThresholdTags: 5,
            comebackBonusPoints: 70,
            comebackWindowHours: 8,
            revengeBonusPoints: 60,
            grudgeOfferExpiryHours: 12,
            finalStretchHours: 3);

        Assert.Equal(8, game.MaxPlayers);
        Assert.Equal(25, game.BasePointsPerTag);
        Assert.Equal(TimeSpan.FromMinutes(12), game.ConfirmationTimeout);
        Assert.Equal(15, game.AssignmentCooldownMinutes);
        Assert.Equal(4, game.MaxRerollsPerPlayer);
        Assert.Equal(5, game.ComebackThresholdTags);
        Assert.Equal(70, game.ComebackBonusPoints);
        Assert.Equal(8, game.ComebackWindowHours);
        Assert.Equal(60, game.RevengeBonusPoints);
        Assert.Equal(12, game.GrudgeOfferExpiryHours);
        Assert.Equal(3, game.FinalStretchHours);
    }

    [Fact]
    public void UpdatePreStartSettings_NullFields_LeaveUnchanged()
    {
        var game = Game.Create(
            "Test", "CODE", DefaultEndAt, 4, 10,
            confirmationTimeout: TimeSpan.FromMinutes(9));

        game.UpdatePreStartSettings(currentPlayerCount: 1, basePointsPerTag: 30);

        Assert.Equal(30, game.BasePointsPerTag);
        Assert.Equal(4, game.MaxPlayers);
        Assert.Equal(TimeSpan.FromMinutes(9), game.ConfirmationTimeout);
        Assert.Equal(30, game.AssignmentCooldownMinutes);
        Assert.Equal(2, game.MaxRerollsPerPlayer);
    }

    [Fact]
    public void UpdatePreStartSettings_Started_ThrowsInvalidOperationException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);
        game.Start();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            game.UpdatePreStartSettings(currentPlayerCount: 1, maxPlayers: 6));
        Assert.Contains("before the game starts", ex.Message);
    }

    [Fact]
    public void UpdatePreStartSettings_MaxPlayersBelowPlayerCount_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.UpdatePreStartSettings(currentPlayerCount: 6, maxPlayers: 5));
        Assert.Contains("maxPlayers", ex.Message);
    }

    [Fact]
    public void UpdatePreStartSettings_NegativeBasePointsPerTag_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.UpdatePreStartSettings(currentPlayerCount: 1, basePointsPerTag: -1));
        Assert.Contains("basePointsPerTag", ex.Message);
    }

    [Fact]
    public void UpdatePreStartSettings_ConfirmationTimeoutZero_ThrowsArgumentOutOfRangeException()
    {
        var game = Game.Create("Test", "CODE", DefaultEndAt, 4, 10);

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            game.UpdatePreStartSettings(currentPlayerCount: 1, confirmationTimeout: TimeSpan.Zero));
        Assert.Contains("confirmationTimeout", ex.Message);
    }
}
