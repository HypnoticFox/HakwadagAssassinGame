using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using Microsoft.Extensions.Logging;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>Coordinates tag submission and resolution.</summary>
public interface ITagService
{
    /// <summary>Submits a tag for the current assignment.</summary>
    Task<TagSubmissionDto> SubmitTagAsync(Guid playerId, SubmitTagRequest request, CancellationToken cancellationToken = default);

    /// <summary>Rerolls the conditions on the player's active assignment.</summary>
    Task<AssignmentDto> RerollConditionsAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Confirms a pending tag.</summary>
    Task<TagSubmissionDto> ConfirmTagAsync(Guid playerId, Guid tagId, CancellationToken cancellationToken = default);

    /// <summary>Denies a pending tag.</summary>
    Task<TagSubmissionDto> DenyTagAsync(Guid playerId, Guid tagId, CancellationToken cancellationToken = default);

    /// <summary>Voids a tag as an administrator; reverting a denied tag reinstates it as confirmed and awards the hunter points.</summary>
    Task<TagSubmissionDto> VoidTagAsync(Guid playerId, Guid tagId, CancellationToken cancellationToken = default);

    /// <summary>Gets the pending tag for a target in a game.</summary>
    Task<TagSubmissionDto?> GetPendingTagAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Gets the pending outgoing tag for a hunter in a game.</summary>
    Task<TagSubmissionDto?> GetPendingOutgoingTagAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Auto-confirms pending tags that have exceeded their game's confirmation timeout.</summary>
    Task<int> AutoConfirmExpiredTagsAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a replacement assignment for a hunter when the cooldown has elapsed and they are eligible.</summary>
    Task<bool> CreateReplacementIfReadyAsync(Guid gameId, Guid hunterId, CancellationToken cancellationToken = default);
}

/// <summary>Default tag orchestration service.</summary>
public sealed class TagService : ITagService
{
    private readonly ITagSubmissionRepository tagRepository;
    private readonly IAssignmentRepository assignmentRepository;
    private readonly IGameRepository gameRepository;
    private readonly IGamePlayerRepository gamePlayerRepository;
    private readonly IPlayerRepository playerRepository;
    private readonly IPushNotificationService pushNotificationService;
    private readonly IConditionLibrary conditionLibrary;
    private readonly IGameEventNotifier gameEventNotifier;
    private readonly IFeedService feedService;
    private readonly ILogger<TagService> logger;

    /// <summary>Initializes the tag service.</summary>
    public TagService(
        ITagSubmissionRepository tagRepository,
        IAssignmentRepository assignmentRepository,
        IGameRepository gameRepository,
        IGamePlayerRepository gamePlayerRepository,
        IPlayerRepository playerRepository,
        IPushNotificationService pushNotificationService,
        IConditionLibrary conditionLibrary,
        IGameEventNotifier gameEventNotifier,
        IFeedService feedService,
        ILogger<TagService> logger)
    {
        this.tagRepository = tagRepository;
        this.assignmentRepository = assignmentRepository;
        this.gameRepository = gameRepository;
        this.gamePlayerRepository = gamePlayerRepository;
        this.playerRepository = playerRepository;
        this.pushNotificationService = pushNotificationService;
        this.conditionLibrary = conditionLibrary;
        this.gameEventNotifier = gameEventNotifier;
        this.feedService = feedService;
        this.logger = logger;
    }

    /// <inheritdoc />
    public async Task<TagSubmissionDto> SubmitTagAsync(Guid playerId, SubmitTagRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var assignment = await assignmentRepository.GetByIdAsync(request.AssignmentId, cancellationToken)
            ?? throw new AssignmentNotFoundException(request.AssignmentId);
        if (assignment.HunterId != playerId || assignment.Status != AssignmentStatus.Active)
        {
            throw new UnauthorizedException("Only the active hunter can submit this assignment.");
        }

        var game = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            throw new InvalidGameStateException("Tags can only be submitted while the game is active.");
        }

        if (assignment.Conditions.All(condition => condition.Id != request.ConditionId))
        {
            throw new InvalidGameStateException("The selected condition does not belong to the assignment.");
        }

        if (game.SafeTimeBlocks.Any(block => block.Contains(DateTimeOffset.UtcNow)))
        {
            throw new SafeTimeBlockViolationException();
        }

        var pending = await tagRepository.GetPendingByTargetIdAsync(assignment.TargetId, cancellationToken);
        if (pending.Any(submission => submission.HunterId == playerId))
        {
            throw new PendingTagExistsException(assignment.TargetId);
        }

        var submission = TagSubmission.Create(
            assignment.Id,
            assignment.HunterId,
            assignment.TargetId,
            request.ConditionId);
        await tagRepository.AddAsync(submission, cancellationToken);
        await pushNotificationService.SendNotificationAsync(
            assignment.TargetId,
            new PushTemplate(
                "push.tagToConfirm",
                null,
                "New tag to confirm",
                "A player has submitted a tag for you to confirm.",
                $"/games/{game.Id}/tag/{submission.Id}"),
            cancellationToken);

        var tagDto = await MapTagWithConditionAsync(submission, assignment, cancellationToken);
        await gameEventNotifier.TagSubmittedAsync(game.Id.ToString(), tagDto, cancellationToken);
        return tagDto;
    }

    /// <inheritdoc />
    public async Task<AssignmentDto> RerollConditionsAsync(
        Guid playerId,
        Guid gameId,
        CancellationToken cancellationToken = default)
    {
        var membership = await ServiceHelpers.RequireMembershipAsync(
            gamePlayerRepository,
            gameId,
            playerId,
            cancellationToken);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            throw new InvalidGameStateException("Conditions can only be rerolled while the game is active.");
        }

        if (game.SafeTimeBlocks.Any(block => block.Contains(DateTimeOffset.UtcNow)))
        {
            throw new InvalidGameStateException("Conditions cannot be rerolled during safe time.");
        }

        if (membership.RerollsUsed >= game.MaxRerollsPerPlayer)
        {
            throw new InvalidGameStateException("No rerolls remaining.");
        }

        var assignment = await assignmentRepository.GetActiveByHunterIdAsync(gameId, playerId, cancellationToken)
            ?? throw new AssignmentNotFoundException(playerId);
        if (assignment.Status != AssignmentStatus.Active)
        {
            throw new AssignmentNotFoundException(assignment.Id);
        }

        if (await GetPendingOutgoingTagAsync(playerId, gameId, cancellationToken) is not null)
        {
            throw new InvalidGameStateException("Conditions cannot be rerolled while you have a pending outgoing tag.");
        }

        var memberships = (await gamePlayerRepository.GetByGameIdAsync(gameId, cancellationToken))
            .Where(item => item.IsActive)
            .ToList();
        var players = new List<Player>(memberships.Count);
        foreach (var activeMembership in memberships)
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                activeMembership.PlayerId,
                cancellationToken));
        }

        var conditions = await ServiceHelpers.CreateConditions(
            game.Id,
            playerId,
            assignment.TargetId,
            players,
            conditionLibrary,
            cancellationToken);
        var target = players.FirstOrDefault(player => player.Id == assignment.TargetId)
            ?? await ServiceHelpers.RequirePlayerAsync(playerRepository, assignment.TargetId, cancellationToken);

        assignment.ReplaceConditions(conditions);
        await assignmentRepository.UpdateAsync(assignment, cancellationToken);

        membership.UseReroll(game.MaxRerollsPerPlayer);
        await gamePlayerRepository.UpdateAsync(membership, cancellationToken);
        await gameEventNotifier.AssignmentChangedAsync(
            game.Id.ToString(),
            playerId.ToString(),
            cancellationToken);

        return ServiceHelpers.MapAssignment(
            assignment,
            target,
            players,
            Math.Max(0, game.MaxRerollsPerPlayer - membership.RerollsUsed));
    }

    /// <inheritdoc />
    public async Task<TagSubmissionDto> ConfirmTagAsync(Guid playerId, Guid tagId, CancellationToken cancellationToken = default)
    {
        var submission = await RequirePendingAsync(tagId, cancellationToken);
        if (submission.TargetId != playerId)
        {
            throw new UnauthorizedException("Only the target can confirm a tag.");
        }

        return await ConfirmTagCoreAsync(submission, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TagSubmissionDto> DenyTagAsync(Guid playerId, Guid tagId, CancellationToken cancellationToken = default)
    {
        var submission = await RequirePendingAsync(tagId, cancellationToken);
        if (submission.TargetId != playerId)
        {
            throw new UnauthorizedException("Only the target can deny a tag.");
        }

        var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken)
            ?? throw new AssignmentNotFoundException(submission.AssignmentId);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);

        submission.Deny();
        assignment.Complete();
        await tagRepository.UpdateAsync(submission, cancellationToken);
        await assignmentRepository.UpdateAsync(assignment, cancellationToken);
        await RecordTagDeniedFeedSafelyAsync(game, submission.TargetId, cancellationToken);
        await CreateReplacementAsync(game, submission.HunterId, cancellationToken);

        await pushNotificationService.SendNotificationAsync(
            submission.HunterId,
            new PushTemplate(
                "push.tagDenied",
                null,
                "Tag denied",
                "Your tag was denied.",
                $"/games/{game.Id}/assignment"),
            cancellationToken);

        var tagDto = await MapTagWithConditionAsync(submission, assignment, cancellationToken);
        await gameEventNotifier.TagResolvedAsync(game.Id.ToString(), tagDto, cancellationToken);
        return tagDto;
    }

    /// <inheritdoc />
    public async Task<TagSubmissionDto> VoidTagAsync(Guid playerId, Guid tagId, CancellationToken cancellationToken = default)
    {
        var submission = await tagRepository.GetByIdAsync(tagId, cancellationToken)
            ?? throw new TagSubmissionNotFoundException(tagId);
        var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken)
            ?? throw new AssignmentNotFoundException(submission.AssignmentId);
        var membership = await ServiceHelpers.RequireMembershipAsync(
            gamePlayerRepository, assignment.GameId, playerId, cancellationToken);
        if (!ServiceHelpers.IsAdmin(membership))
        {
            throw new UnauthorizedException("Only a game administrator can void a tag.");
        }

        var reinstated = submission.Status == TagStatus.Denied;
        Game? scoreGame = null;
        Condition? confirmedCondition = null;
        LeadChange? scoreLeadChange = null;

        if (submission.Status == TagStatus.Confirmed)
        {
            scoreGame = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);
            var memberships = await gamePlayerRepository.GetByGameIdAsync(assignment.GameId, cancellationToken);
            var hunterMembership = FindMembership(memberships, submission.HunterId);
            var previousLeader = GetLeader(memberships);
            confirmedCondition = assignment.Conditions.FirstOrDefault(item => item.Id == submission.ConditionId);
            var points = scoreGame.BasePointsPerTag
                + (confirmedCondition is null
                    ? 0
                    : scoreGame.ConditionBonuses.GetValueOrDefault(confirmedCondition.Type));
            hunterMembership.RemoveScore(points);
            await gamePlayerRepository.UpdateAsync(hunterMembership, cancellationToken);
            scoreLeadChange = FindLeadChange(previousLeader, memberships);
        }

        if (submission.Status == TagStatus.Pending)
        {
            submission.Void();
            await tagRepository.UpdateAsync(submission, cancellationToken);
        }
        else if (submission.Status == TagStatus.Confirmed)
        {
            submission.Void();
            await tagRepository.UpdateAsync(submission, cancellationToken);
        }
        else if (submission.Status == TagStatus.Denied)
        {
            scoreGame = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);
            var memberships = await gamePlayerRepository.GetByGameIdAsync(assignment.GameId, cancellationToken);
            var hunterMembership = FindMembership(memberships, submission.HunterId);
            var previousLeader = GetLeader(memberships);
            confirmedCondition = assignment.Conditions.FirstOrDefault(item => item.Id == submission.ConditionId);
            var points = scoreGame.BasePointsPerTag
                + (confirmedCondition is null
                    ? 0
                    : scoreGame.ConditionBonuses.GetValueOrDefault(confirmedCondition.Type));
            submission.Reinstate();
            hunterMembership.AddScore(points);
            await gamePlayerRepository.UpdateAsync(hunterMembership, cancellationToken);
            await tagRepository.UpdateAsync(submission, cancellationToken);
            scoreLeadChange = FindLeadChange(previousLeader, memberships);
        }
        else
        {
            throw new InvalidGameStateException("Only pending, confirmed or denied tags can be handled.");
        }

        var tagDto = await MapTagWithConditionAsync(submission, assignment, cancellationToken);
        await gameEventNotifier.TagResolvedAsync(assignment.GameId.ToString(), tagDto, cancellationToken);
        var gameUrl = $"/games/{assignment.GameId}";
        if (reinstated && scoreGame is not null)
        {
            await RecordTagConfirmedFeedSafelyAsync(
                scoreGame,
                submission.HunterId,
                submission.TargetId,
                confirmedCondition?.Describe() ?? "the required condition",
                cancellationToken);
        }

        if (scoreGame is not null && scoreLeadChange is not null)
        {
            await RecordLeadChangeFeedSafelyAsync(scoreGame, scoreLeadChange, cancellationToken);
        }

        if (reinstated)
        {
            await Task.WhenAll(
                SendNotificationSafelyAsync(
                    submission.HunterId,
                    new PushTemplate(
                        "push.tagReinstatedHunter",
                        null,
                        "Tag reinstated",
                        "Your denied tag was reviewed by an admin and confirmed. Points awarded.",
                        gameUrl),
                    cancellationToken),
                SendNotificationSafelyAsync(
                    submission.TargetId,
                    new PushTemplate(
                        "push.tagReinstatedTarget",
                        null,
                        "Tag reinstated",
                        "A tag you denied was reviewed by an admin and confirmed.",
                        gameUrl),
                    cancellationToken));
            await gameEventNotifier.ScoreUpdatedAsync(assignment.GameId.ToString(), cancellationToken);
        }
        else
        {
            await Task.WhenAll(
                SendNotificationSafelyAsync(
                    submission.HunterId,
                    new PushTemplate(
                        "push.tagVoided",
                        null,
                        "Tag voided",
                        "An admin voided this tag. No points were awarded.",
                        gameUrl),
                    cancellationToken),
                SendNotificationSafelyAsync(
                    submission.TargetId,
                    new PushTemplate(
                        "push.tagVoided",
                        null,
                        "Tag voided",
                        "An admin voided this tag. No points were awarded.",
                        gameUrl),
                    cancellationToken));
        }

        return tagDto;
    }

    /// <inheritdoc />
    public async Task<TagSubmissionDto?> GetPendingTagAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default)
    {
        await ServiceHelpers.RequireMembershipAsync(gamePlayerRepository, gameId, playerId, cancellationToken);
        var submissions = await tagRepository.GetPendingByTargetIdAsync(playerId, cancellationToken);
        foreach (var submission in submissions.Where(item => item.Status == TagStatus.Pending))
        {
            var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken);
            if (assignment?.GameId == gameId)
            {
                return await MapTagWithConditionAsync(submission, assignment, cancellationToken);
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<TagSubmissionDto?> GetPendingOutgoingTagAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default)
    {
        await ServiceHelpers.RequireMembershipAsync(gamePlayerRepository, gameId, playerId, cancellationToken);
        var submissions = await tagRepository.GetPendingByHunterIdAsync(playerId, cancellationToken);
        foreach (var submission in submissions.Where(item => item.Status == TagStatus.Pending))
        {
            var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken);
            if (assignment?.GameId == gameId)
            {
                return await MapTagWithConditionAsync(submission, assignment, cancellationToken);
            }
        }

        return null;
    }

    private async Task<TagSubmissionDto> MapTagWithConditionAsync(
        TagSubmission submission,
        Assignment? assignment,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Player> players = Array.Empty<Player>();
        if (assignment?.Conditions.FirstOrDefault(condition => condition.Id == submission.ConditionId)
            is WithSpecificPersonCondition { TargetPersonId: Guid personId })
        {
            var person = await playerRepository.GetByIdAsync(personId, cancellationToken);
            if (person is not null)
            {
                players = [person];
            }
        }

        return ServiceHelpers.MapTag(submission, assignment, players);
    }

    private async Task<TagSubmission> RequirePendingAsync(Guid tagId, CancellationToken cancellationToken)
    {
        var submission = await tagRepository.GetByIdAsync(tagId, cancellationToken)
            ?? throw new TagSubmissionNotFoundException(tagId);
        if (submission.Status != TagStatus.Pending)
        {
            throw new InvalidGameStateException("Only a pending tag can be resolved.");
        }
        return submission;
    }

    private async Task<TagSubmissionDto> ConfirmTagCoreAsync(TagSubmission submission, CancellationToken cancellationToken)
    {
        var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken)
            ?? throw new AssignmentNotFoundException(submission.AssignmentId);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);
        var memberships = await gamePlayerRepository.GetByGameIdAsync(game.Id, cancellationToken);
        var hunterMembership = FindMembership(memberships, submission.HunterId);
        var previousLeader = GetLeader(memberships);
        var condition = assignment.Conditions.First(item => item.Id == submission.ConditionId);

        submission.Confirm();
        assignment.Complete();
        await tagRepository.UpdateAsync(submission, cancellationToken);
        await assignmentRepository.UpdateAsync(assignment, cancellationToken);

        hunterMembership.AddScore(game.BasePointsPerTag + game.ConditionBonuses.GetValueOrDefault(condition.Type));
        await gamePlayerRepository.UpdateAsync(hunterMembership, cancellationToken);
        var leadChange = FindLeadChange(previousLeader, memberships);
        await RecordTagConfirmedFeedSafelyAsync(
            game,
            submission.HunterId,
            submission.TargetId,
            condition.Describe(),
            cancellationToken);
        if (leadChange is not null)
        {
            await RecordLeadChangeFeedSafelyAsync(game, leadChange, cancellationToken);
        }

        await CreateReplacementAsync(game, submission.HunterId, cancellationToken, memberships);

        await SendNotificationSafelyAsync(
            submission.HunterId,
            new PushTemplate(
                "push.tagConfirmed",
                null,
                "Tag confirmed",
                "Your tag was confirmed.",
                $"/games/{game.Id}/assignment"),
            cancellationToken);

        // Notify clients that the tag was resolved
        var tagDto = await MapTagWithConditionAsync(submission, assignment, cancellationToken);
        await gameEventNotifier.TagResolvedAsync(game.Id.ToString(), tagDto, cancellationToken);
        await gameEventNotifier.ScoreUpdatedAsync(game.Id.ToString(), cancellationToken);

        return tagDto;
    }

    private async Task SendNotificationSafelyAsync(
        Guid playerId,
        PushTemplate template,
        CancellationToken cancellationToken)
    {
        try
        {
            await pushNotificationService.SendNotificationAsync(
                playerId,
                template,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Sending push notification {Title} to player {PlayerId} failed.",
                template.FallbackTitle,
                playerId);
        }
    }

    /// <inheritdoc />
    public async Task<int> AutoConfirmExpiredTagsAsync(CancellationToken cancellationToken = default)
    {
        var pending = await tagRepository.GetAllPendingAsync(cancellationToken);
        var confirmed = 0;
        foreach (var submission in pending)
        {
            if (submission.Status != TagStatus.Pending)
            {
                continue;
            }

            var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken);
            if (assignment is null)
            {
                continue;
            }

            var game = await gameRepository.GetByIdAsync(assignment.GameId, cancellationToken);
            if (game is null || game.Status != GameStatus.Active)
            {
                continue;
            }

            if (DateTimeOffset.UtcNow - submission.SubmittedAt < game.ConfirmationTimeout)
            {
                continue;
            }

            try
            {
                await ConfirmTagCoreAsync(submission, cancellationToken);
                await SendNotificationSafelyAsync(
                    submission.TargetId,
                    new PushTemplate(
                        "push.tagAutoConfirmed",
                        null,
                        "Tag auto-confirmed",
                        "Your pending tag was automatically confirmed because it was not confirmed in time.",
                        $"/games/{game.Id}"),
                    cancellationToken);
                confirmed++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (InvalidOperationException)
            {
                // Resolved concurrently by a player — nothing to do.
            }
            catch (UnauthorizedException)
            {
                // The hunter left the game while the tag was pending — nothing to award.
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Auto-confirming tag {TagId} failed.", submission.Id);
            }
        }

        return confirmed;
    }

    /// <inheritdoc />
    public async Task<bool> CreateReplacementIfReadyAsync(
        Guid gameId,
        Guid hunterId,
        CancellationToken cancellationToken = default)
    {
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            return false;
        }

        if (await assignmentRepository.GetActiveByHunterIdAsync(gameId, hunterId, cancellationToken) is not null)
        {
            return false;
        }

        var latest = await assignmentRepository.GetMostRecentByHunterIdAsync(gameId, hunterId, cancellationToken);
        if (latest is null || latest.Status != AssignmentStatus.Completed)
        {
            return false;
        }

        if (game.AssignmentCooldownMinutes > 0
            && latest.AssignedAt + TimeSpan.FromMinutes(game.AssignmentCooldownMinutes) > DateTimeOffset.UtcNow)
        {
            return false;
        }

        await CreateReplacementCoreAsync(game, hunterId, cancellationToken);
        return true;
    }

    private async Task CreateReplacementAsync(
        Game game,
        Guid hunterId,
        CancellationToken cancellationToken,
        IReadOnlyList<GamePlayer>? gameMemberships = null)
    {
        if (game.Status != GameStatus.Active)
        {
            return;
        }

        if (await IsInCooldownAsync(game, hunterId, cancellationToken))
        {
            return;
        }

        await CreateReplacementCoreAsync(game, hunterId, cancellationToken, gameMemberships);
    }

    private async Task<bool> IsInCooldownAsync(Game game, Guid hunterId, CancellationToken cancellationToken)
    {
        if (game.AssignmentCooldownMinutes <= 0)
        {
            return false;
        }

        var latest = await assignmentRepository.GetMostRecentByHunterIdAsync(game.Id, hunterId, cancellationToken);
        return latest is not null
            && latest.AssignedAt + TimeSpan.FromMinutes(game.AssignmentCooldownMinutes) > DateTimeOffset.UtcNow;
    }

    private async Task CreateReplacementCoreAsync(
        Game game,
        Guid hunterId,
        CancellationToken cancellationToken,
        IReadOnlyList<GamePlayer>? gameMemberships = null)
    {
        if (await assignmentRepository.GetActiveByHunterIdAsync(game.Id, hunterId, cancellationToken) is not null)
        {
            return;
        }

        gameMemberships ??= await gamePlayerRepository.GetByGameIdAsync(game.Id, cancellationToken);
        var memberships = gameMemberships.Where(item => item.IsActive).ToList();
        if (memberships.Count < 3)
        {
            return;
        }

        var index = memberships.FindIndex(item => item.PlayerId == hunterId);
        if (index < 0)
        {
            return;
        }

        var targets = ServiceHelpers.CreateDerangement(memberships);
        var players = new List<Player>(memberships.Count);
        foreach (var membership in memberships)
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(playerRepository, membership.PlayerId, cancellationToken));
        }

        var conditions = await ServiceHelpers.CreateConditions(
            game.Id,
            hunterId,
            targets[index],
            players,
            conditionLibrary,
            cancellationToken);
        var replacement = Assignment.Create(
            game.Id,
            hunterId,
            targets[index],
            conditions);
        await assignmentRepository.AddAsync(replacement, cancellationToken);

        // Notify the hunter that their assignment changed
        await gameEventNotifier.AssignmentChangedAsync(game.Id.ToString(), hunterId.ToString(), cancellationToken);

        if (game.Status == GameStatus.Active && replacement.Status == AssignmentStatus.Active)
        {
            var target = players.Single(player => player.Id == replacement.TargetId);
            await SendNotificationSafelyAsync(
                hunterId,
                ServiceHelpers.CreateAssignmentPushTemplate(
                    target.DisplayName,
                    replacement.Conditions,
                    players,
                    $"/games/{game.Id}/assignment"),
                cancellationToken);
        }
    }

    private async Task RecordTagConfirmedFeedSafelyAsync(
        Game game,
        Guid hunterPlayerId,
        Guid targetPlayerId,
        string condition,
        CancellationToken cancellationToken)
    {
        await RecordFeedSafelyAsync(FeedEventType.TagConfirmed, game.Id, async () =>
        {
            var hunter = await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                hunterPlayerId,
                cancellationToken);
            var target = await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                targetPlayerId,
                cancellationToken);
            await feedService.RecordTagConfirmedAsync(
                game.Id,
                hunter.Id,
                hunter.DisplayName,
                target.Id,
                target.DisplayName,
                condition,
                game.CreatedAt,
                cancellationToken);
        }, cancellationToken);
    }

    private async Task RecordTagDeniedFeedSafelyAsync(
        Game game,
        Guid targetPlayerId,
        CancellationToken cancellationToken)
    {
        await RecordFeedSafelyAsync(FeedEventType.TagDenied, game.Id, async () =>
        {
            var target = await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                targetPlayerId,
                cancellationToken);
            await feedService.RecordTagDeniedAsync(
                game.Id,
                target.Id,
                target.DisplayName,
                game.CreatedAt,
                cancellationToken);
        }, cancellationToken);
    }

    private async Task RecordLeadChangeFeedSafelyAsync(
        Game game,
        LeadChange leadChange,
        CancellationToken cancellationToken)
    {
        await RecordFeedSafelyAsync(FeedEventType.LeadChange, game.Id, async () =>
        {
            var newLeader = await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                leadChange.NewLeaderPlayerId,
                cancellationToken);
            var oldLeader = leadChange.OldLeaderPlayerId is Guid oldLeaderId
                ? await ServiceHelpers.RequirePlayerAsync(playerRepository, oldLeaderId, cancellationToken)
                : null;
            await feedService.RecordLeadChangeAsync(
                game.Id,
                newLeader.Id,
                newLeader.DisplayName,
                oldLeader?.Id,
                oldLeader?.DisplayName,
                game.CreatedAt,
                cancellationToken);
        }, cancellationToken);
    }

    private async Task RecordFeedSafelyAsync(
        FeedEventType feedEventType,
        Guid gameId,
        Func<Task> recordAsync,
        CancellationToken cancellationToken)
    {
        try
        {
            await recordAsync();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Recording {FeedEventType} feed event for game {GameId} failed.",
                feedEventType,
                gameId);
        }
    }

    private static GamePlayer FindMembership(IReadOnlyList<GamePlayer> memberships, Guid playerId) =>
        memberships.FirstOrDefault(membership => membership.PlayerId == playerId)
        ?? throw new UnauthorizedException("The player is not a member of this game.");

    private static GamePlayer? GetLeader(IReadOnlyList<GamePlayer> memberships) =>
        memberships
            .Where(membership => membership.IsActive && membership.IsParticipating)
            .OrderByDescending(membership => membership.Score)
            .ThenBy(membership => membership.PlayerId)
            .FirstOrDefault();

    private static LeadChange? FindLeadChange(
        GamePlayer? previousLeader,
        IReadOnlyList<GamePlayer> memberships)
    {
        var newLeader = GetLeader(memberships);
        return newLeader is null || previousLeader?.PlayerId == newLeader.PlayerId
            ? null
            : new LeadChange(newLeader.PlayerId, previousLeader?.PlayerId);
    }

    private sealed record LeadChange(Guid NewLeaderPlayerId, Guid? OldLeaderPlayerId);
}
