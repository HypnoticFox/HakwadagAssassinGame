using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class TagServiceTests
{
    private readonly ITagSubmissionRepository tagRepository = Substitute.For<ITagSubmissionRepository>();
    private readonly IAssignmentRepository assignmentRepository = Substitute.For<IAssignmentRepository>();
    private readonly IGameRepository gameRepository = Substitute.For<IGameRepository>();
    private readonly IGamePlayerRepository gamePlayerRepository = Substitute.For<IGamePlayerRepository>();
    private readonly IPlayerRepository playerRepository = Substitute.For<IPlayerRepository>();
    private readonly IPushNotificationService pushNotificationService = Substitute.For<IPushNotificationService>();
    private readonly IConditionLibrary conditionLibrary = Substitute.For<IConditionLibrary>();
    private readonly IGameEventNotifier gameEventNotifier = Substitute.For<IGameEventNotifier>();
    private readonly IFeedService feedService = Substitute.For<IFeedService>();
    private readonly TagService sut;

    private static readonly Guid HunterId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();
    private static readonly Guid AdminId = Guid.NewGuid();
    private static readonly Guid GameId = Guid.NewGuid();
    private static readonly Guid ConditionId = Guid.NewGuid();
    private static readonly Guid AssignmentId = Guid.NewGuid();

    public TagServiceTests()
    {
        sut = new TagService(
            tagRepository, assignmentRepository, gameRepository,
            gamePlayerRepository, playerRepository,
            pushNotificationService, conditionLibrary, gameEventNotifier,
            feedService,
            Substitute.For<ILogger<TagService>>());
    }

    private static Game CreateActiveGame() =>
        Game.Create("TestGame", "CODE",
            DateTimeOffset.UtcNow.AddDays(1), 10, 100,
            new Dictionary<ConditionType, int> { { ConditionType.Alone, 15 } },
            TimeSpan.FromMinutes(15),
            createdAt: DateTimeOffset.UtcNow.AddHours(-13));

    private static Assignment CreateActiveAssignment()
    {
        var condition = AloneCondition.Create();
        // Set a known condition ID via the base constructor
        var assignment = Assignment.Create(
            GameId, HunterId, TargetId,
            new List<Condition> { condition },
            id: AssignmentId);
        return assignment;
    }

    // ── SubmitTagAsync ─────────────────────────────────────────────────────

    [Fact]
    public async Task RerollConditionsAsync_Valid_RerollsConditionsWithoutChangingTargetOrAssignmentTime()
    {
        var (assignment, membership) = ConfigureRerollState();
        var originalConditionId = assignment.Conditions[0].Id;

        var result = await sut.RerollConditionsAsync(HunterId, GameId);

        Assert.Equal(TargetId, result.Target.Id);
        Assert.Equal(assignment.AssignedAt, result.AssignedAt);
        Assert.NotEqual(originalConditionId, result.Conditions[0].Id);
        Assert.Equal(1, result.RerollsRemaining);
        Assert.Equal(1, membership.RerollsUsed);
        await assignmentRepository.Received(1).UpdateAsync(assignment, Arg.Any<CancellationToken>());
        await gamePlayerRepository.Received(1).UpdateAsync(membership, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RerollConditionsAsync_InSafeTime_ThrowsInvalidGameStateException()
    {
        var (assignment, _) = ConfigureRerollState(inSafeTime: true);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.RerollConditionsAsync(HunterId, GameId));

        await assignmentRepository.DidNotReceive().UpdateAsync(assignment, Arg.Any<CancellationToken>());
        await gamePlayerRepository.DidNotReceive()
            .UpdateAsync(Arg.Any<GamePlayer>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RerollConditionsAsync_PendingOutgoingTag_ThrowsInvalidGameStateException()
    {
        var (assignment, _) = ConfigureRerollState(hasPendingOutgoingTag: true);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.RerollConditionsAsync(HunterId, GameId));

        await assignmentRepository.DidNotReceive().UpdateAsync(assignment, Arg.Any<CancellationToken>());
        await gamePlayerRepository.DidNotReceive()
            .UpdateAsync(Arg.Any<GamePlayer>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RerollConditionsAsync_LimitReached_ThrowsInvalidGameStateException()
    {
        ConfigureRerollState(rerollsUsed: 2);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.RerollConditionsAsync(HunterId, GameId));

        await assignmentRepository.DidNotReceive()
            .UpdateAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RerollConditionsAsync_LibraryContainsCurrentConditions_ReturnsDifferentConditions()
    {
        var (assignment, _) = ConfigureRerollState(libraryConditions: new List<Condition>
        {
            AloneCondition.Create(),
            WithXPeopleCondition.Create(3),
            CustomCondition.Create("Custom"),
        });

        var result = await sut.RerollConditionsAsync(HunterId, GameId);

        // The assignment's current condition is Alone and must not be drawn again.
        Assert.Equal(2, result.Conditions.Count);
        Assert.DoesNotContain(result.Conditions, condition => condition.Type == ConditionType.Alone);
        Assert.Contains(result.Conditions, condition => condition.Type == ConditionType.WithXPeople);
        Assert.Contains(result.Conditions, condition => condition.Type == ConditionType.Custom);
        Assert.Equal(TargetId, result.Target.Id);
        Assert.Equal(assignment.AssignedAt, result.AssignedAt);
        await assignmentRepository.Received(1).UpdateAsync(assignment, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RerollConditionsAsync_ExclusionWouldEmptyPool_FallsBackToFullLibrary()
    {
        // The library only holds the condition the assignment already has, so excluding it
        // would leave nothing to draw from.
        var (assignment, _) = ConfigureRerollState();
        var originalConditionId = assignment.Conditions[0].Id;

        var result = await sut.RerollConditionsAsync(HunterId, GameId);

        // The library has only one distinct template, so it is repeated to reach the fixed count of two.
        Assert.Equal(2, result.Conditions.Count);
        Assert.All(result.Conditions, condition =>
        {
            Assert.Equal(ConditionType.Alone, condition.Type);
            Assert.NotEqual(originalConditionId, condition.Id);
        });
        Assert.Equal(TargetId, result.Target.Id);
        await assignmentRepository.Received(1).UpdateAsync(assignment, Arg.Any<CancellationToken>());
    }

    private (Assignment Assignment, GamePlayer Membership) ConfigureRerollState(
        int rerollsUsed = 0,
        bool inSafeTime = false,
        bool hasPendingOutgoingTag = false,
        IReadOnlyList<Condition>? libraryConditions = null)
    {
        var game = Game.Create(
            "TestGame",
            "CODE",
            DateTimeOffset.UtcNow.AddDays(1),
            10,
            100,
            id: GameId);
        game.Start();
        if (inSafeTime)
        {
            game.SafeTimeBlocks.Add(SafeTimeBlock.Create(
                new DateTimeOffset(2025, 6, 15, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2025, 6, 15, 23, 59, 59, TimeSpan.Zero)));
        }

        var assignment = CreateActiveAssignment();
        var membership = GamePlayer.Create(
            GameId,
            HunterId,
            GameRole.Player,
            rerollsUsed);
        var targetMembership = GamePlayer.Create(GameId, TargetId, GameRole.Player);
        var hunter = Player.Create("hunter@test.com", "Hunter", id: HunterId);
        var target = Player.Create("target@test.com", "Target", id: TargetId);
        var pendingTags = hasPendingOutgoingTag
            ? new List<TagSubmission>
            {
                TagSubmission.Create(
                    assignment.Id,
                    HunterId,
                    TargetId,
                    assignment.Conditions[0].Id)
            }
            : [];

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(membership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { membership, targetMembership });
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>()).Returns(hunter);
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>()).Returns(target);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(assignment);
        assignmentRepository.GetByIdAsync(assignment.Id, Arg.Any<CancellationToken>()).Returns(assignment);
        tagRepository.GetPendingByHunterIdAsync(HunterId, Arg.Any<CancellationToken>()).Returns(pendingTags);
        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(libraryConditions ?? new List<Condition> { AloneCondition.Create() });
        gameEventNotifier.AssignmentChangedAsync(GameId.ToString(), HunterId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        return (assignment, membership);
    }

    // ── AbandonAssignmentAsync ─────────────────────────────────────────────

    private (Assignment Assignment, GamePlayer Membership, Game Game) ConfigureAbandonState(
        bool hasActiveAssignment = true,
        bool hasPendingOutgoingTag = false)
    {
        var game = Game.Create(
            "TestGame",
            "CODE",
            DateTimeOffset.UtcNow.AddDays(1),
            10,
            100,
            id: GameId);
        game.Start();

        var membership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var assignment = CreateActiveAssignment();
        var pendingTags = hasPendingOutgoingTag
            ? new List<TagSubmission>
            {
                TagSubmission.Create(
                    assignment.Id,
                    HunterId,
                    TargetId,
                    assignment.Conditions[0].Id)
            }
            : [];

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(membership);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(hasActiveAssignment ? assignment : null);
        assignmentRepository.GetByIdAsync(assignment.Id, Arg.Any<CancellationToken>()).Returns(assignment);
        tagRepository.GetPendingByHunterIdAsync(HunterId, Arg.Any<CancellationToken>()).Returns(pendingTags);
        gameEventNotifier.AssignmentChangedAsync(GameId.ToString(), HunterId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        return (assignment, membership, game);
    }

    [Fact]
    public async Task AbandonAssignmentAsync_Valid_AbandonsAssignmentAndMarksMembership()
    {
        var (assignment, membership, _) = ConfigureAbandonState();

        await sut.AbandonAssignmentAsync(HunterId, GameId);

        Assert.Equal(AssignmentStatus.Abandoned, assignment.Status);
        Assert.NotNull(membership.LastAbandonedAt);
        await assignmentRepository.Received(1).UpdateAsync(assignment, Arg.Any<CancellationToken>());
        await gamePlayerRepository.Received(1).UpdateAsync(membership, Arg.Any<CancellationToken>());
        await gameEventNotifier.Received(1).AssignmentChangedAsync(
            GameId.ToString(), HunterId.ToString(), Arg.Any<CancellationToken>());
        await pushNotificationService.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Any<PushTemplate>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AbandonAssignmentAsync_NoActiveAssignment_ThrowsAssignmentNotFoundException()
    {
        ConfigureAbandonState(hasActiveAssignment: false);

        await Assert.ThrowsAsync<AssignmentNotFoundException>(() =>
            sut.AbandonAssignmentAsync(HunterId, GameId));

        await assignmentRepository.DidNotReceive().UpdateAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
        await gamePlayerRepository.DidNotReceive().UpdateAsync(Arg.Any<GamePlayer>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AbandonAssignmentAsync_PendingOutgoingTag_ThrowsInvalidGameStateException()
    {
        var (assignment, _, _) = ConfigureAbandonState(hasPendingOutgoingTag: true);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.AbandonAssignmentAsync(HunterId, GameId));

        Assert.Equal(AssignmentStatus.Active, assignment.Status);
        await assignmentRepository.DidNotReceive().UpdateAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
        await gamePlayerRepository.DidNotReceive().UpdateAsync(Arg.Any<GamePlayer>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AbandonAssignmentAsync_GameNotActive_ThrowsInvalidGameStateException()
    {
        var game = CreateActiveGame(); // NotStarted
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, HunterId, GameRole.Player));

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.AbandonAssignmentAsync(HunterId, GameId));

        await assignmentRepository.DidNotReceive().UpdateAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitTagAsync_Valid_SubmitsAndReturnsDto()
    {
        var game = CreateActiveGame();
        game.Start();
        // Create assignment with known condition
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);

        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission>());

        var request = new SubmitTagRequest(AssignmentId, assignment.Conditions[0].Id);
        var result = await sut.SubmitTagAsync(HunterId, request);

        Assert.NotNull(result);
        Assert.Equal(TagStatus.Pending, result.Status);
        Assert.Equal("condition.alone", result.Condition?.Key);
        Assert.Null(result.Condition?.Params);
        await tagRepository.Received(1).AddAsync(Arg.Any<TagSubmission>(), Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            TargetId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagToConfirm"
                && template.Url == $"/games/{game.Id}/tag/{result.Id}"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitTagAsync_NullRequest_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            sut.SubmitTagAsync(HunterId, null!));
    }

    [Fact]
    public async Task SubmitTagAsync_AssignmentNotFound_ThrowsAssignmentNotFoundException()
    {
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        await Assert.ThrowsAsync<AssignmentNotFoundException>(() =>
            sut.SubmitTagAsync(HunterId, new SubmitTagRequest(AssignmentId, ConditionId)));
    }

    [Fact]
    public async Task SubmitTagAsync_NotHunter_ThrowsUnauthorizedException()
    {
        var assignment = CreateActiveAssignment();
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.SubmitTagAsync(TargetId, new SubmitTagRequest(AssignmentId, ConditionId)));
    }

    [Fact]
    public async Task SubmitTagAsync_AssignmentCompleted_ThrowsUnauthorizedException()
    {
        var assignment = CreateActiveAssignment();
        assignment.Complete();
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.SubmitTagAsync(HunterId, new SubmitTagRequest(AssignmentId, ConditionId)));
    }

    [Fact]
    public async Task SubmitTagAsync_GameNotActive_ThrowsInvalidGameStateException()
    {
        var game = CreateActiveGame(); // NotStarted, not Active
        var assignment = CreateActiveAssignment();

        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.SubmitTagAsync(HunterId, new SubmitTagRequest(AssignmentId, assignment.Conditions[0].Id)));
    }

    [Fact]
    public async Task SubmitTagAsync_ConditionNotInAssignment_ThrowsInvalidGameStateException()
    {
        var game = CreateActiveGame();
        game.Start();
        var assignment = CreateActiveAssignment();

        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        var unknownConditionId = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.SubmitTagAsync(HunterId, new SubmitTagRequest(AssignmentId, unknownConditionId)));
    }

    [Fact]
    public async Task SubmitTagAsync_InSafeTime_ThrowsSafeTimeBlockViolationException()
    {
        // Create a game with an always-active safe time block
        var game = CreateActiveGame();
        game.SafeTimeBlocks.Add(
            SafeTimeBlock.Create(
                new DateTimeOffset(2025, 6, 15, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2025, 6, 15, 23, 59, 59, TimeSpan.Zero)));
        game.Start();
        var assignment = CreateActiveAssignment();

        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        await Assert.ThrowsAsync<SafeTimeBlockViolationException>(() =>
            sut.SubmitTagAsync(HunterId, new SubmitTagRequest(AssignmentId, assignment.Conditions[0].Id)));
    }

    [Fact]
    public async Task SubmitTagAsync_SameHunterAlreadyHasPendingTag_ThrowsPendingTagExistsException()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var game = CreateActiveGame();
        game.Start();

        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission>
            {
                TagSubmission.Create(AssignmentId, HunterId, TargetId, Guid.NewGuid())
            });

        await Assert.ThrowsAsync<PendingTagExistsException>(() =>
            sut.SubmitTagAsync(HunterId, new SubmitTagRequest(AssignmentId, assignment.Conditions[0].Id)));
    }

    [Fact]
    public async Task SubmitTagAsync_DifferentHunterTargetHasPendingTag_SubmitsSuccessfully()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var game = CreateActiveGame();
        game.Start();

        var otherHunterId = Guid.NewGuid();
        var otherAssignmentId = Guid.NewGuid();

        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission>
            {
                TagSubmission.Create(otherAssignmentId, otherHunterId, TargetId, Guid.NewGuid())
            });

        var request = new SubmitTagRequest(AssignmentId, assignment.Conditions[0].Id);
        var result = await sut.SubmitTagAsync(HunterId, request);

        Assert.NotNull(result);
        Assert.Equal(TagStatus.Pending, result.Status);
        await tagRepository.Received(1).AddAsync(Arg.Any<TagSubmission>(), Arg.Any<CancellationToken>());
    }

    // ── ConfirmTagAsync ────────────────────────────────────────────────────

    [Fact]
    public async Task ConfirmTagAsync_Valid_ConfirmsAndCreatesReplacement()
    {
        var game = CreateActiveGame();
        game.Start();
        // Override game ID to match GameId constant
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);

        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var thirdPlayerId = Guid.NewGuid();
        var thirdPlayerMembership = GamePlayer.Create(GameId, thirdPlayerId, GameRole.Player);
        thirdPlayerMembership.AddScore(300);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(hunterMembership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer>
            {
                hunterMembership,
                GamePlayer.Create(GameId, TargetId, GameRole.Player),
                thirdPlayerMembership
            });

        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<Condition>());
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(thirdPlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("third@test.com", "Third", id: thirdPlayerId));
        feedService.RecordTagConfirmedAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<DateTimeOffset?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Feed is unavailable.")));

        var result = await sut.ConfirmTagAsync(TargetId, submission.Id);

        Assert.NotNull(result);
        Assert.Equal(TagStatus.Confirmed, result.Status);
        Assert.Equal("condition.alone", result.Condition?.Key);
        await tagRepository.Received(1).UpdateAsync(submission, Arg.Any<CancellationToken>());
        await assignmentRepository.Received(1).UpdateAsync(assignment, Arg.Any<CancellationToken>());
        await gamePlayerRepository.Received(1).UpdateAsync(hunterMembership, Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagConfirmed"
                && template.FallbackTitle == "Tag confirmed"
                && template.FallbackBody == "Your tag was confirmed."
                && template.Url == $"/games/{game.Id}/assignment"),
            Arg.Any<CancellationToken>());
        await feedService.Received(1).RecordTagConfirmedAsync(
            GameId,
            HunterId,
            "Hunter",
            TargetId,
            "Target",
            "Alone",
            "In je eentje",
            game.CreatedAt,
            Arg.Any<DateTimeOffset?>(),
            Arg.Any<CancellationToken>());
        await feedService.DidNotReceive().RecordLeadChangeAsync(
            Arg.Any<Guid>(),
            Arg.Any<Guid>(),
            Arg.Any<string>(),
            Arg.Any<Guid?>(),
            Arg.Any<string?>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<DateTimeOffset?>(),
            Arg.Any<CancellationToken>());
        // base 100 + 15 condition bonus for Alone + 50 comeback bonus: the hunter trails the
        // leader (300) by the default three tags and has never tagged before.
        Assert.Equal(165, hunterMembership.Score);
        Assert.Equal(50, submission.BonusPoints);
        Assert.Equal([BadgeType.FirstBlood], hunterMembership.Badges.Select(badge => badge.Type));
    }

    [Fact]
    public async Task ConfirmTagAsync_WhenHunterTakesLead_RecordsLeadChange()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(
            GameId,
            HunterId,
            TargetId,
            new List<Condition> { aloneCondition },
            id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var oldLeaderId = Guid.NewGuid();
        var oldLeaderMembership = GamePlayer.Create(GameId, oldLeaderId, GameRole.Player);
        oldLeaderMembership.AddScore(100);
        var memberships = new List<GamePlayer>
        {
            hunterMembership,
            GamePlayer.Create(GameId, TargetId, GameRole.Player),
            oldLeaderMembership
        };

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(memberships);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(oldLeaderId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("leader@test.com", "Old Leader", id: oldLeaderId));
        playerRepository.GetByIdAsync(memberships[1].PlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("third@test.com", "Third", id: memberships[1].PlayerId));
        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<Condition>());

        await sut.ConfirmTagAsync(TargetId, submission.Id);

        await feedService.Received(1).RecordLeadChangeAsync(
            GameId,
            HunterId,
            "Hunter",
            oldLeaderId,
            "Old Leader",
            game.CreatedAt,
            Arg.Any<DateTimeOffset?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmTagAsync_WithBackdatedResolvedAt_RecordsFeedEntriesAtResolvedTime()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(
            GameId,
            HunterId,
            TargetId,
            new List<Condition> { aloneCondition },
            id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var oldLeaderId = Guid.NewGuid();
        var oldLeaderMembership = GamePlayer.Create(GameId, oldLeaderId, GameRole.Player);
        oldLeaderMembership.AddScore(100);
        var memberships = new List<GamePlayer>
        {
            hunterMembership,
            GamePlayer.Create(GameId, TargetId, GameRole.Player),
            oldLeaderMembership
        };

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(memberships);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(oldLeaderId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("leader@test.com", "Old Leader", id: oldLeaderId));
        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<Condition>());

        var resolvedAt = DateTimeOffset.UtcNow.AddHours(-5);
        await sut.ConfirmTagAsync(TargetId, submission.Id, resolvedAt: resolvedAt);

        Assert.NotNull(submission.ResolvedAt);
        Assert.Equal(resolvedAt, submission.ResolvedAt.Value);
        await feedService.Received(1).RecordTagConfirmedAsync(
            GameId,
            HunterId,
            "Hunter",
            TargetId,
            "Target",
            "Alone",
            "In je eentje",
            game.CreatedAt,
            Arg.Is<DateTimeOffset?>(occurredAt => occurredAt == resolvedAt),
            Arg.Any<CancellationToken>());
        await feedService.Received(1).RecordLeadChangeAsync(
            GameId,
            HunterId,
            "Hunter",
            oldLeaderId,
            "Old Leader",
            game.CreatedAt,
            Arg.Is<DateTimeOffset?>(occurredAt => occurredAt == resolvedAt),
            Arg.Any<CancellationToken>());
        await feedService.Received(1).RecordBadgeAwardedAsync(
            GameId,
            BadgeType.FirstBlood,
            HunterId,
            "Hunter",
            TargetId,
            "Target",
            game.CreatedAt,
            Arg.Is<DateTimeOffset?>(occurredAt => occurredAt == resolvedAt),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmTagAsync_NotTarget_ThrowsUnauthorizedException()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.ConfirmTagAsync(HunterId, submission.Id));
    }

    [Fact]
    public async Task ConfirmTagAsync_NotPending_ThrowsInvalidGameStateException()
    {
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, Guid.NewGuid());
        submission.Confirm(); // already confirmed

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.ConfirmTagAsync(TargetId, submission.Id));
    }

    [Fact]
    public async Task ConfirmTagAsync_SubmissionNotFound_ThrowsTagSubmissionNotFoundException()
    {
        var tagId = Guid.NewGuid();
        tagRepository.GetByIdAsync(tagId, Arg.Any<CancellationToken>()).Returns((TagSubmission?)null);

        await Assert.ThrowsAsync<TagSubmissionNotFoundException>(() =>
            sut.ConfirmTagAsync(TargetId, tagId));
    }

    // ── DenyTagAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task DenyTagAsync_Valid_DeniesTagAndCompletesAssignment()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        var game = CreateActiveGame(); // NotStarted, so no replacement is created

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.DenyTagAsync(TargetId, submission.Id);

        Assert.NotNull(result);
        Assert.Equal(TagStatus.Denied, result.Status);
        Assert.Equal("condition.alone", result.Condition?.Key);
        Assert.Equal(AssignmentStatus.Completed, assignment.Status);
        await tagRepository.Received(1).UpdateAsync(submission, Arg.Any<CancellationToken>());
        await assignmentRepository.Received(1).UpdateAsync(assignment, Arg.Any<CancellationToken>());
        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagDenied"
                && template.Url == $"/games/{game.Id}/assignment"),
            Arg.Any<CancellationToken>());
        await feedService.Received(1).RecordTagDeniedAsync(
            game.Id,
            TargetId,
            "Target",
            game.CreatedAt,
            Arg.Is<DateTimeOffset?>(occurredAt => occurredAt == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DenyTagAsync_ActiveGame_NotInCooldown_CreatesReplacement()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var thirdPlayerId = Guid.NewGuid();
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer>
            {
                hunterMembership,
                GamePlayer.Create(GameId, TargetId, GameRole.Player),
                GamePlayer.Create(GameId, thirdPlayerId, GameRole.Player)
            });

        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<Condition>());
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(thirdPlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("third@test.com", "Third", id: thirdPlayerId));

        var result = await sut.DenyTagAsync(TargetId, submission.Id);

        Assert.Equal(TagStatus.Denied, result.Status);
        await assignmentRepository.Received(1).AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DenyTagAsync_ActiveGame_ReplacementDrawsFromFullLibrary()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var thirdPlayerId = Guid.NewGuid();
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer>
            {
                hunterMembership,
                GamePlayer.Create(GameId, TargetId, GameRole.Player),
                GamePlayer.Create(GameId, thirdPlayerId, GameRole.Player)
            });

        // The replacement is a fresh assignment, so no condition is excluded even though the
        // completed assignment had an Alone condition.
        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<Condition> { AloneCondition.Create(), WithXPeopleCondition.Create(2) });
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(thirdPlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("third@test.com", "Third", id: thirdPlayerId));

        Assignment? created = null;
        assignmentRepository.AddAsync(Arg.Do<Assignment>(replacement => created = replacement), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await sut.DenyTagAsync(TargetId, submission.Id);

        Assert.NotNull(created);
        // The library holds two templates, so both are always selected.
        Assert.Equal(2, created!.Conditions.Count);
        Assert.Contains(created.Conditions, condition => condition is AloneCondition);
        Assert.Contains(created.Conditions, condition => condition is WithXPeopleCondition { MinPeople: 2 });
    }

    [Fact]
    public async Task DenyTagAsync_ActiveGame_InCooldown_DoesNotCreateReplacement()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        // Most recent assignment was just assigned — still inside the 30 minute cooldown.
        var latest = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, assignedAt: DateTimeOffset.UtcNow);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(latest);

        await sut.DenyTagAsync(TargetId, submission.Id);

        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DenyTagAsync_NotTarget_ThrowsUnauthorizedException()
    {
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, Guid.NewGuid());
        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.DenyTagAsync(HunterId, submission.Id));
    }

    [Fact]
    public async Task DenyTagAsync_NotPending_ThrowsInvalidGameStateException()
    {
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, Guid.NewGuid());
        submission.Confirm();

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);

        await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.DenyTagAsync(TargetId, submission.Id));
    }

    // ── VoidTagAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task VoidTagAsync_AdminVoidsPending_Voids()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        var adminMembership = GamePlayer.Create(GameId, AdminId, GameRole.CoAdmin);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gamePlayerRepository.GetAsync(GameId, AdminId, Arg.Any<CancellationToken>()).Returns(adminMembership);

        var result = await sut.VoidTagAsync(AdminId, submission.Id);

        Assert.NotNull(result);
        Assert.Equal(TagStatus.Voided, result.Status);
        Assert.Equal("condition.alone", result.Condition?.Key);
        await tagRepository.Received(1).UpdateAsync(submission, Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagVoided"
                && template.Url == $"/games/{GameId}"),
            Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            TargetId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagVoided"
                && template.Url == $"/games/{GameId}"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VoidTagAsync_AdminVoidsConfirmed_ReversesScore()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        submission.Confirm();

        var adminMembership = GamePlayer.Create(GameId, AdminId, GameRole.Creator);
        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var targetMembership = GamePlayer.Create(GameId, TargetId, GameRole.Player);
        // Score is base 100 + alone bonus 15 = 115
        hunterMembership.AddScore(115);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetAsync(GameId, AdminId, Arg.Any<CancellationToken>()).Returns(adminMembership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { adminMembership, hunterMembership, targetMembership });
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.VoidTagAsync(AdminId, submission.Id);

        Assert.Equal(TagStatus.Voided, result.Status);
        Assert.Equal(0, hunterMembership.Score);
        await gamePlayerRepository.Received(1).UpdateAsync(hunterMembership, Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagVoided"
                && template.Url == $"/games/{GameId}"),
            Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            TargetId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagVoided"
                && template.Url == $"/games/{GameId}"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VoidTagAsync_NotAdmin_ThrowsUnauthorizedException()
    {
        var assignment = CreateActiveAssignment();
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, Guid.NewGuid());
        var playerMembership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(playerMembership);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.VoidTagAsync(PlayerId, submission.Id));
    }

    private static readonly Guid PlayerId = Guid.NewGuid();

    [Fact]
    public async Task VoidTagAsync_AlreadyVoided_ThrowsInvalidGameStateException()
    {
        var assignment = CreateActiveAssignment();
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, Guid.NewGuid()); // Pending

        var adminMembership = GamePlayer.Create(GameId, AdminId, GameRole.Creator);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gamePlayerRepository.GetAsync(GameId, AdminId, Arg.Any<CancellationToken>()).Returns(adminMembership);

        // First void works (pending → voided)
        await sut.VoidTagAsync(AdminId, submission.Id);

        // Tag is now Voided - second call hits the else branch
        var ex = await Assert.ThrowsAsync<InvalidGameStateException>(() =>
            sut.VoidTagAsync(AdminId, submission.Id));
        Assert.Contains("Only pending, confirmed or denied tags can be handled.", ex.Message);
    }

    [Fact]
    public async Task VoidTagAsync_AdminRevertsDeniedTag_ReinstatesAndAwardsPoints()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        assignment.Complete(); // Denial already completed the assignment.
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        submission.Deny();

        var adminMembership = GamePlayer.Create(GameId, AdminId, GameRole.Creator);
        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var targetMembership = GamePlayer.Create(GameId, TargetId, GameRole.Player);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetAsync(GameId, AdminId, Arg.Any<CancellationToken>()).Returns(adminMembership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { adminMembership, hunterMembership, targetMembership });
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));

        var result = await sut.VoidTagAsync(AdminId, submission.Id);

        Assert.Equal(TagStatus.Confirmed, result.Status);
        Assert.Equal(AssignmentStatus.Completed, assignment.Status);
        Assert.Equal(115, hunterMembership.Score); // base 100 + alone bonus 15
        await gamePlayerRepository.Received(1).UpdateAsync(hunterMembership, Arg.Any<CancellationToken>());
        await tagRepository.Received(1).UpdateAsync(submission, Arg.Any<CancellationToken>());
        await assignmentRepository.DidNotReceive().UpdateAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagReinstatedHunter"
                && template.Url == $"/games/{GameId}"),
            Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            TargetId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagReinstatedTarget"
                && template.Url == $"/games/{GameId}"),
            Arg.Any<CancellationToken>());
        await gameEventNotifier.Received(1).ScoreUpdatedAsync(GameId.ToString(), Arg.Any<CancellationToken>());
        await feedService.Received(1).RecordTagConfirmedAsync(
            GameId,
            HunterId,
            "Hunter",
            TargetId,
            "Target",
            "Alone",
            "In je eentje",
            game.CreatedAt,
            Arg.Is<DateTimeOffset?>(occurredAt => occurredAt == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VoidTagAsync_NotAdminRevertsDeniedTag_ThrowsUnauthorizedException()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        submission.Deny();
        var playerMembership = GamePlayer.Create(GameId, PlayerId, GameRole.Player);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gamePlayerRepository.GetAsync(GameId, PlayerId, Arg.Any<CancellationToken>()).Returns(playerMembership);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.VoidTagAsync(PlayerId, submission.Id));
    }

    // ── GetPendingTagAsync ────────────────────────────────────────────────

    [Fact]
    public async Task GetPendingTagAsync_Valid_ReturnsDto()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        gamePlayerRepository.GetAsync(GameId, TargetId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, TargetId, GameRole.Player));
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);

        var result = await sut.GetPendingTagAsync(TargetId, GameId);

        Assert.NotNull(result);
        Assert.Equal(submission.Id, result.Id);
        Assert.Equal("condition.alone", result.Condition?.Key);
        Assert.Null(result.Condition?.Params);
    }

    [Fact]
    public async Task GetPendingTagAsync_WithSpecificPersonCondition_ReturnsLocalizedFragment()
    {
        var personId = Guid.NewGuid();
        var person = Player.Create("specific@test.com", "Casey", id: personId);
        var condition = WithSpecificPersonCondition.Create(personId);
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { condition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, condition.Id);

        gamePlayerRepository.GetAsync(GameId, TargetId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, TargetId, GameRole.Player));
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        playerRepository.GetByIdAsync(personId, Arg.Any<CancellationToken>()).Returns(person);

        var result = await sut.GetPendingTagAsync(TargetId, GameId, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("condition.withSpecificPerson", result.Condition?.Key);
        Assert.Equal("Casey", result.Condition!.Params?["name"]);
    }

    [Fact]
    public async Task GetPendingTagAsync_NoPending_ReturnsNull()
    {
        gamePlayerRepository.GetAsync(GameId, TargetId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, TargetId, GameRole.Player));
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission>());

        var result = await sut.GetPendingTagAsync(TargetId, GameId);
        Assert.Null(result);
    }

    [Fact]
    public async Task GetPendingTagAsync_NotMember_ThrowsUnauthorizedException()
    {
        gamePlayerRepository.GetAsync(GameId, TargetId, Arg.Any<CancellationToken>())
            .Returns((GamePlayer?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.GetPendingTagAsync(TargetId, GameId));
    }

    [Fact]
    public async Task GetPendingTagAsync_PendingFromDifferentGame_ReturnsNull()
    {
        var otherGameId = Guid.NewGuid();
        var otherAssignment = Assignment.Create(otherGameId, HunterId, TargetId,
            new List<Condition> { AloneCondition.Create() });
        var submission = TagSubmission.Create(otherAssignment.Id, HunterId, TargetId, Guid.NewGuid());

        gamePlayerRepository.GetAsync(GameId, TargetId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, TargetId, GameRole.Player));
        tagRepository.GetPendingByTargetIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(submission.AssignmentId, Arg.Any<CancellationToken>())
            .Returns(otherAssignment);

        var result = await sut.GetPendingTagAsync(TargetId, GameId);
        Assert.Null(result);
    }

    // ── GetPendingOutgoingTagAsync ────────────────────────────────────────

    [Fact]
    public async Task GetPendingOutgoingTagAsync_Valid_ReturnsDto()
    {
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);

        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, HunterId, GameRole.Player));
        tagRepository.GetPendingByHunterIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);

        var result = await sut.GetPendingOutgoingTagAsync(HunterId, GameId);

        Assert.NotNull(result);
        Assert.Equal(submission.Id, result.Id);
        Assert.Equal(submission.TargetId, result.TargetId);
        Assert.Equal("condition.alone", result.Condition?.Key);
        Assert.Null(result.Condition?.Params);
    }

    [Fact]
    public async Task GetPendingOutgoingTagAsync_NoPending_ReturnsNull()
    {
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, HunterId, GameRole.Player));
        tagRepository.GetPendingByHunterIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission>());

        var result = await sut.GetPendingOutgoingTagAsync(HunterId, GameId);
        Assert.Null(result);
    }

    [Fact]
    public async Task GetPendingOutgoingTagAsync_NotMember_ThrowsUnauthorizedException()
    {
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((GamePlayer?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            sut.GetPendingOutgoingTagAsync(HunterId, GameId));
    }

    [Fact]
    public async Task GetPendingOutgoingTagAsync_PendingFromDifferentGame_ReturnsNull()
    {
        var otherGameId = Guid.NewGuid();
        var otherAssignment = Assignment.Create(otherGameId, HunterId, TargetId,
            new List<Condition> { AloneCondition.Create() });
        var submission = TagSubmission.Create(otherAssignment.Id, HunterId, TargetId, Guid.NewGuid());

        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(GamePlayer.Create(GameId, HunterId, GameRole.Player));
        tagRepository.GetPendingByHunterIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(submission.AssignmentId, Arg.Any<CancellationToken>())
            .Returns(otherAssignment);

        var result = await sut.GetPendingOutgoingTagAsync(HunterId, GameId);
        Assert.Null(result);
    }

    // ── Cooldown enforcement on confirmation ──────────────────────────────

    [Fact]
    public async Task ConfirmTagAsync_StillInCooldown_DoesNotCreateReplacement()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        // The most recent assignment (the one being resolved) was just assigned,
        // so the replacement is still inside the 30 minute cooldown.
        var latest = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, assignedAt: DateTimeOffset.UtcNow);

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(hunterMembership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { hunterMembership });

        var result = await sut.ConfirmTagAsync(TargetId, submission.Id);

        Assert.Equal(TagStatus.Confirmed, result.Status);
        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmTagAsync_CooldownElapsed_CreatesReplacement()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id);
        // The most recent assignment was assigned over an hour ago — outside the cooldown.
        var latest = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, assignedAt: DateTimeOffset.UtcNow.AddHours(-1));

        tagRepository.GetByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var thirdPlayerId = Guid.NewGuid();
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(hunterMembership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer>
            {
                hunterMembership,
                GamePlayer.Create(GameId, TargetId, GameRole.Player),
                GamePlayer.Create(GameId, thirdPlayerId, GameRole.Player)
            });

        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>());
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(thirdPlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("third@test.com", "Third", id: thirdPlayerId));

        var result = await sut.ConfirmTagAsync(TargetId, submission.Id);

        Assert.Equal(TagStatus.Confirmed, result.Status);
        await assignmentRepository.Received(1).AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    // ── AutoConfirmExpiredTagsAsync ───────────────────────────────────────

    [Fact]
    public async Task AutoConfirmExpiredTagsAsync_ExpiredPending_ConfirmsAndAwardsPoints()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id,
            submittedAt: DateTimeOffset.UtcNow.AddHours(-1)); // older than the 15 minute timeout

        tagRepository.GetAllPendingAsync(Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(hunterMembership);
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { hunterMembership });

        pushNotificationService
            .When(service => service.SendNotificationAsync(
                HunterId,
                Arg.Is<PushTemplate>(template =>
                    template.Key == "push.tagConfirmed"
                    && template.Url == $"/games/{game.Id}/assignment"),
                Arg.Any<CancellationToken>()))
            .Do(_ => throw new InvalidOperationException("Simulated push delivery failure."));

        var confirmed = await sut.AutoConfirmExpiredTagsAsync();

        Assert.Equal(1, confirmed);
        Assert.Equal(TagStatus.Confirmed, submission.Status);
        Assert.Equal(AssignmentStatus.Completed, assignment.Status);
        Assert.Equal(115, hunterMembership.Score); // base 100 + 15 Alone bonus
        await tagRepository.Received(1).UpdateAsync(submission, Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagConfirmed"
                && template.Url == $"/games/{game.Id}/assignment"),
            Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            TargetId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.tagAutoConfirmed"
                && template.FallbackTitle == "Tag auto-confirmed"
                && template.Url == $"/games/{game.Id}"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AutoConfirmExpiredTagsAsync_NotYetExpired_DoesNotConfirm()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id,
            submittedAt: DateTimeOffset.UtcNow); // younger than the 15 minute timeout

        tagRepository.GetAllPendingAsync(Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        var confirmed = await sut.AutoConfirmExpiredTagsAsync();

        Assert.Equal(0, confirmed);
        Assert.Equal(TagStatus.Pending, submission.Status);
        await tagRepository.DidNotReceive().UpdateAsync(submission, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AutoConfirmExpiredTagsAsync_GameNotActive_DoesNotConfirm()
    {
        var game = CreateActiveGame(); // NotStarted
        var aloneCondition = AloneCondition.Create();
        var assignment = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { aloneCondition }, id: AssignmentId);
        var submission = TagSubmission.Create(AssignmentId, HunterId, TargetId, aloneCondition.Id,
            submittedAt: DateTimeOffset.UtcNow.AddHours(-1));

        tagRepository.GetAllPendingAsync(Arg.Any<CancellationToken>())
            .Returns(new List<TagSubmission> { submission });
        assignmentRepository.GetByIdAsync(AssignmentId, Arg.Any<CancellationToken>()).Returns(assignment);
        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        var confirmed = await sut.AutoConfirmExpiredTagsAsync();

        Assert.Equal(0, confirmed);
        Assert.Equal(TagStatus.Pending, submission.Status);
    }

    // ── CreateReplacementIfReadyAsync ─────────────────────────────────────

    [Fact]
    public async Task CreateReplacementIfReadyAsync_CooldownElapsed_CreatesReplacement()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var latest = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { AloneCondition.Create() },
            assignedAt: DateTimeOffset.UtcNow.AddHours(-1));
        latest.Complete();

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var hunterMembership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        var thirdPlayerId = Guid.NewGuid();
        gamePlayerRepository.GetByGameIdAsync(GameId, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer>
            {
                hunterMembership,
                GamePlayer.Create(GameId, TargetId, GameRole.Player),
                GamePlayer.Create(GameId, thirdPlayerId, GameRole.Player)
            });

        conditionLibrary.GetAsync(GameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>());
        playerRepository.GetByIdAsync(HunterId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("hunter@test.com", "Hunter", id: HunterId));
        playerRepository.GetByIdAsync(TargetId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("target@test.com", "Target", id: TargetId));
        playerRepository.GetByIdAsync(thirdPlayerId, Arg.Any<CancellationToken>())
            .Returns(Player.Create("third@test.com", "Third", id: thirdPlayerId));

        var created = await sut.CreateReplacementIfReadyAsync(GameId, HunterId);

        Assert.True(created);
        await assignmentRepository.Received(1).AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.assignment"
                && template.Params != null
                && template.Params["target"] != ""
                && template.Params["conditions"] == "Alone; Alone"
                && template.Params["conditionsNl"] == "In je eentje; In je eentje"
                && template.Conditions != null
                && template.Conditions.Count == 2
                && template.Conditions[0].Key == "condition.alone"
                && template.Conditions[1].Key == "condition.alone"
                && template.FallbackBody.Contains("new target", StringComparison.OrdinalIgnoreCase)
                && template.FallbackBody.Contains("Conditions:", StringComparison.Ordinal)
                && template.FallbackBody.Contains("Alone", StringComparison.Ordinal)
                && template.Url == $"/games/{GameId}/assignment"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_StillInCooldown_ReturnsFalse()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        var latest = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { AloneCondition.Create() },
            assignedAt: DateTimeOffset.UtcNow);
        latest.Complete();

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(latest);

        var created = await sut.CreateReplacementIfReadyAsync(GameId, HunterId);

        Assert.False(created);
        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_AbandonedAssignmentStillInCooldown_ReturnsFalse()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);
        // The assignment was assigned long ago, but was just abandoned — the cooldown
        // must anchor from the abandon moment, not the original assignment time.
        var abandoned = Assignment.Create(GameId, HunterId, TargetId,
            new List<Condition> { AloneCondition.Create() },
            assignedAt: DateTimeOffset.UtcNow.AddHours(-1));
        abandoned.Abandon();
        var membership = GamePlayer.Create(GameId, HunterId, GameRole.Player);
        membership.MarkAbandoned(DateTimeOffset.UtcNow);

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        gamePlayerRepository.GetAsync(GameId, HunterId, Arg.Any<CancellationToken>()).Returns(membership);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns((Assignment?)null);
        assignmentRepository.GetMostRecentByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(abandoned);

        var created = await sut.CreateReplacementIfReadyAsync(GameId, HunterId);

        Assert.False(created);
        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_HasActiveAssignment_ReturnsFalse()
    {
        var game = CreateActiveGame();
        game.Start();
        typeof(Game).GetProperty(nameof(Game.Id))!.SetValue(game, GameId);

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);
        assignmentRepository.GetActiveByHunterIdAsync(GameId, HunterId, Arg.Any<CancellationToken>())
            .Returns(Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]));

        var created = await sut.CreateReplacementIfReadyAsync(GameId, HunterId);

        Assert.False(created);
        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_GameNotActive_ReturnsFalse()
    {
        var game = CreateActiveGame(); // NotStarted

        gameRepository.GetByIdAsync(GameId, Arg.Any<CancellationToken>()).Returns(game);

        var created = await sut.CreateReplacementIfReadyAsync(GameId, HunterId);

        Assert.False(created);
        await assignmentRepository.DidNotReceive().AddAsync(Arg.Any<Assignment>(), Arg.Any<CancellationToken>());
    }
}
