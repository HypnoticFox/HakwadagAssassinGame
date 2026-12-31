using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class AssignmentServiceTests
{
    private readonly IAssignmentRepository assignmentRepository = Substitute.For<IAssignmentRepository>();
    private readonly IPlayerRepository playerRepository = Substitute.For<IPlayerRepository>();
    private readonly IGamePlayerRepository gamePlayerRepository = Substitute.For<IGamePlayerRepository>();
    private readonly IGameRepository gameRepository = Substitute.For<IGameRepository>();
    private readonly ITagSubmissionRepository tagRepository = Substitute.For<ITagSubmissionRepository>();
    private readonly AssignmentService sut;

    private static readonly Guid PlayerId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();
    private static readonly Guid GameId = Guid.NewGuid();

    public AssignmentServiceTests()
    {
        sut = new AssignmentService(assignmentRepository, playerRepository, gamePlayerRepository, gameRepository, tagRepository);
    }

    // ── GetMyAssignmentAsync ───────────────────────────────────────────────

    [Fact]
    public async Task GetMyAssignmentAsync_Valid_ReturnsAssignmentDto()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player, rerollsUsed: 1);
        var game = Game.Create(
            "Test",
            "CODE",
            DateTimeOffset.UtcNow.AddDays(1),
            4,
            100,
            id: GameId,
            maxRerollsPerPlayer: 3);
        var target = Player.Create("target@test.com", "Target", id: TargetId);
        var assignment = Assignment.Create(GameId, PlayerId, TargetId,
            new List<Condition> { AloneCondition.Create() });

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(assignment);
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>()).Returns(target);
        playerRepository.GetByIdAsync(PlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: PlayerId));
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { membership });

        var result = await sut.GetMyAssignmentAsync(PlayerId, GameId);

        Assert.NotNull(result);
        Assert.Equal(assignment.Id, result.Id);
        Assert.Equal(TargetId, result.Target.Id);
        Assert.Equal("Target", result.Target.DisplayName);
        Assert.Equal(2, result.RerollsRemaining);
    }

    [Fact]
    public async Task GetMyAssignmentAsync_NotMember_ThrowsUnauthorizedException()
    {
        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((GamePlayer?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.GetMyAssignmentAsync(PlayerId, GameId));
    }

    [Fact]
    public async Task GetMyAssignmentAsync_NoActiveAssignment_ThrowsAssignmentNotFoundException()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        await Assert.ThrowsAsync<AssignmentNotFoundException>(() =>
            sut.GetMyAssignmentAsync(PlayerId, GameId));
    }

    [Fact]
    public async Task GetMyAssignmentAsync_NonActiveStatus_ThrowsAssignmentNotFoundException()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);
        var assignment = Assignment.Create(GameId, PlayerId, TargetId,
            new List<Condition> { AloneCondition.Create() });
        assignment.Complete(); // Now completed, not active

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(assignment);

        await Assert.ThrowsAsync<AssignmentNotFoundException>(() =>
            sut.GetMyAssignmentAsync(PlayerId, GameId));
    }

    // ── GetNextAvailabilityAsync ──────────────────────────────────────────

    [Fact]
    public async Task GetNextAvailability_ActiveAssignment_ReturnsNull()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);
        var game = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, 10);
        var active = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()]);

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(active);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.NotNull(result);
        Assert.Null(result.AvailableAt);
    }

    [Fact]
    public async Task GetNextAvailability_InCooldown_ReturnsCooldownExpiry()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);
        var game = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, 10,
            assignmentCooldownMinutes: 30);
        var latest = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()],
            assignedAt: DateTimeOffset.UtcNow.AddMinutes(-10));

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.NotNull(result);
        Assert.NotNull(result.AvailableAt);
        // Cooldown expires 30 minutes after the last assignment (10 minutes ago) → ~20 minutes from now.
        Assert.True(result.AvailableAt > DateTimeOffset.UtcNow.AddMinutes(19));
        Assert.True(result.AvailableAt <= DateTimeOffset.UtcNow.AddMinutes(21));
    }

    [Fact]
    public async Task GetNextAvailability_AbandonedAnchorsCooldown()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);
        membership.MarkAbandoned(DateTimeOffset.UtcNow.AddMinutes(-5));
        var game = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, 10,
            assignmentCooldownMinutes: 30);
        // The most recent assignment was assigned long ago, so only the abandonment
        // anchors the cooldown.
        var latest = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()],
            assignedAt: DateTimeOffset.UtcNow.AddHours(-2));
        latest.Abandon();

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.NotNull(result.AvailableAt);
        // Cooldown expires 30 minutes after abandonment (5 minutes ago) → ~25 minutes from now.
        Assert.True(result.AvailableAt > DateTimeOffset.UtcNow.AddMinutes(24));
        Assert.True(result.AvailableAt <= DateTimeOffset.UtcNow.AddMinutes(26));
    }

    [Fact]
    public async Task GetNextAvailability_CooldownElapsed_ReturnsNow()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);
        var game = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, 10,
            assignmentCooldownMinutes: 30);
        var latest = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()],
            assignedAt: DateTimeOffset.UtcNow.AddHours(-1));

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.NotNull(result);
        Assert.NotNull(result.AvailableAt);
        Assert.True(result.AvailableAt <= DateTimeOffset.UtcNow.AddSeconds(5));
    }

    [Fact]
    public async Task GetNextAvailability_NoAssignmentHistory_ReturnsNow()
    {
        var membership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);
        var game = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, 10,
            assignmentCooldownMinutes: 30);

        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.NotNull(result);
        Assert.NotNull(result.AvailableAt);
        Assert.True(result.AvailableAt <= DateTimeOffset.UtcNow.AddSeconds(5));
    }

    [Fact]
    public async Task GetNextAvailability_NotMember_ThrowsUnauthorizedException()
    {
        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((GamePlayer?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.GetNextAvailabilityAsync(PlayerId, GameId));
    }

    // ── Revenge ──────────────────────────────────────────────────────────

    private static Game ActiveGame(int basePointsPerTag = 100, DateTimeOffset? createdAt = null)
    {
        var game = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, basePointsPerTag, id: GameId,
            createdAt: createdAt ?? DateTimeOffset.UtcNow.AddHours(-13));
        game.Start();
        return game;
    }

    private void ConfigureMembership(Game game, GamePlayer membership)
    {
        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(membership);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        playerRepository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Player.Create("player@test.com", "Player", id: callInfo.Arg<Guid>()));
    }

    private void ConfigureTagger(Guid taggerId, string taggerName, DateTimeOffset taggedAt)
    {
        var taggerAssignment = Assignment.Create(GameId, taggerId, PlayerId, [AloneCondition.Create()]);
        taggerAssignment.Complete();
        var tag = TagSubmission.Create(taggerAssignment.Id, taggerId, PlayerId, taggerAssignment.Conditions[0].Id);
        tag.Confirm(taggedAt);
        assignmentRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<Assignment> { taggerAssignment });
        tagRepository.GetByAssignmentIdAsync(taggerAssignment.Id, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { tag });
        playerRepository.GetByIdAsync(taggerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("tagger@test.com", taggerName, id: taggerId));
    }

    [Fact]
    public async Task GetMyAssignment_BehindHunterWithTagger_CanSwitchToRevenge()
    {
        var game = ActiveGame();
        var taggerId = Guid.NewGuid();
        var membership = GamePlayer.Create(GameId, PlayerId);
        var assignment = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()]);
        var leader = GamePlayer.Create(GameId, Guid.NewGuid(), GameRole.Player);
        leader.AddScore(300);
        ConfigureMembership(game, membership);
        ConfigureTagger(taggerId, "Tagger", DateTimeOffset.UtcNow.AddHours(-1));
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(assignment);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { membership, leader, GamePlayer.Create(GameId, taggerId) });
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.GetMyAssignmentAsync(PlayerId, GameId);

        Assert.False(result.IsRevenge);
        Assert.True(result.CanSwitchToRevenge);
        Assert.Equal(taggerId, result.RevengeTarget?.Id);
        Assert.Equal("Tagger", result.RevengeTarget?.DisplayName);
        Assert.NotNull(result.RevengeCandidates);
        var candidate = Assert.Single(result.RevengeCandidates);
        Assert.Equal(taggerId, candidate.Id);
        Assert.Equal("Tagger", candidate.DisplayName);
    }

    [Fact]
    public async Task GetMyAssignment_BehindHunterInYoungGame_CannotSwitchToRevengeButStillHasCandidates()
    {
        // The game is only minutes old, so the passive switch-to-revenge path is not yet available,
        // even though the hunter is behind and has an outstanding tagger.
        var game = ActiveGame(createdAt: DateTimeOffset.UtcNow.AddMinutes(-5));
        var taggerId = Guid.NewGuid();
        var membership = GamePlayer.Create(GameId, PlayerId);
        var assignment = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()]);
        var leader = GamePlayer.Create(GameId, Guid.NewGuid(), GameRole.Player);
        leader.AddScore(300);
        ConfigureMembership(game, membership);
        ConfigureTagger(taggerId, "Tagger", DateTimeOffset.UtcNow.AddHours(-1));
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(assignment);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { membership, leader, GamePlayer.Create(GameId, taggerId) });
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.GetMyAssignmentAsync(PlayerId, GameId);

        Assert.False(result.IsRevenge);
        Assert.False(result.CanSwitchToRevenge);
        // Candidates are still computed so the frontend can show them once the game crosses the age threshold.
        Assert.Equal(taggerId, result.RevengeTarget?.Id);
        Assert.NotNull(result.RevengeCandidates);
        Assert.Single(result.RevengeCandidates);
    }

    [Fact]
    public async Task GetMyAssignment_NotBehind_CannotSwitchToRevenge()
    {
        var game = ActiveGame();
        var membership = GamePlayer.Create(GameId, PlayerId);
        var assignment = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()]);
        ConfigureMembership(game, membership);
        ConfigureTagger(Guid.NewGuid(), "Tagger", DateTimeOffset.UtcNow.AddHours(-1));
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(assignment);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { membership });
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.GetMyAssignmentAsync(PlayerId, GameId);

        Assert.False(result.CanSwitchToRevenge);
        Assert.Null(result.RevengeTarget);
    }

    [Fact]
    public async Task GetMyAssignment_RevengeAssignment_CannotSwitchToRevenge()
    {
        var game = ActiveGame();
        var taggerId = Guid.NewGuid();
        var membership = GamePlayer.Create(GameId, PlayerId);
        var assignment = Assignment.Create(GameId, PlayerId, TargetId, [AloneCondition.Create()], isRevenge: true);
        var leader = GamePlayer.Create(GameId, Guid.NewGuid(), GameRole.Player);
        leader.AddScore(300);
        ConfigureMembership(game, membership);
        ConfigureTagger(taggerId, "Tagger", DateTimeOffset.UtcNow.AddHours(-1));
        assignmentRepository.GetActiveByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns(assignment);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { membership, leader, GamePlayer.Create(GameId, taggerId) });
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.GetMyAssignmentAsync(PlayerId, GameId);

        Assert.True(result.IsRevenge);
        Assert.False(result.CanSwitchToRevenge);
        Assert.Null(result.RevengeTarget);
    }

    [Fact]
    public async Task GetNextAvailability_PendingOffer_ExposesCandidatesAndExpiry()
    {
        var game = ActiveGame();
        var taggerId = Guid.NewGuid();
        var taggedAt = DateTimeOffset.UtcNow.AddHours(-1);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(20);
        var membership = GamePlayer.Create(GameId, PlayerId);
        membership.SetGrudgeOffer(new GrudgeOffer([taggerId], DateTimeOffset.UtcNow.AddHours(-4), expiresAt));
        ConfigureMembership(game, membership);
        ConfigureTagger(taggerId, "Tagger", taggedAt);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.Equal(expiresAt, result.AvailableAt);
        Assert.NotNull(result.GrudgeOffer);
        var candidate = Assert.Single(result.GrudgeOffer.Candidates);
        Assert.Equal(taggerId, candidate.Id);
        Assert.Equal("Tagger", candidate.DisplayName);
        Assert.Equal(taggedAt, candidate.LastTaggedAt);
        Assert.Equal(expiresAt, result.GrudgeOffer.ExpiresAt);
    }

    [Fact]
    public async Task GetNextAvailability_ExpiredOffer_ExposesNoOffer()
    {
        var game = ActiveGame();
        var membership = GamePlayer.Create(GameId, PlayerId);
        membership.SetGrudgeOffer(new GrudgeOffer(
            [Guid.NewGuid()],
            DateTimeOffset.UtcNow.AddHours(-25),
            DateTimeOffset.UtcNow.AddHours(-1)));
        ConfigureMembership(game, membership);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.Null(result.GrudgeOffer);
        Assert.NotNull(result.AvailableAt);
    }

    [Fact]
    public async Task GetNextAvailability_NoOffer_ExposesNoOffer()
    {
        var game = ActiveGame();
        ConfigureMembership(game, GamePlayer.Create(GameId, PlayerId));
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, PlayerId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        var result = await sut.GetNextAvailabilityAsync(PlayerId, GameId);

        Assert.Null(result.GrudgeOffer);
    }
}
