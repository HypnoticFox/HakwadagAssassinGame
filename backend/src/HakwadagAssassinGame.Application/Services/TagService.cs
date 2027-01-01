using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>Coordinates tag submission and resolution.</summary>
public interface ITagService
{
    /// <summary>Submits a tag for the current assignment.</summary>
    /// <param name="submittedAt">Optional submission time override used by dev tooling to backdate history.</param>
    Task<TagSubmissionDto> SubmitTagAsync(
        Guid playerId,
        SubmitTagRequest request,
        CancellationToken cancellationToken = default,
        DateTimeOffset? submittedAt = null);

    /// <summary>Rerolls the conditions on the player's active assignment.</summary>
    Task<AssignmentDto> RerollConditionsAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Confirms a pending tag.</summary>
    /// <param name="resolvedAt">Optional resolution time override used by dev tooling to backdate history.</param>
    Task<TagSubmissionDto> ConfirmTagAsync(
        Guid playerId,
        Guid tagId,
        CancellationToken cancellationToken = default,
        DateTimeOffset? resolvedAt = null);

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

    /// <summary>
    /// Creates the hunter's next assignment immediately, ignoring the assignment cooldown.
    /// Returns null when a grudge offer is pending or when no assignment can be created.
    /// </summary>
    Task<AssignmentDto?> ForceAssignmentAsync(Guid gameId, Guid hunterId, CancellationToken cancellationToken = default);

    /// <summary>Switches the player's active normal assignment to a revenge assignment on an outstanding tagger (or the most recent by default).</summary>
    Task<AssignmentDto> SwitchToRevengeAsync(Guid playerId, Guid gameId, Guid? targetPlayerId, CancellationToken cancellationToken = default);

    /// <summary>Abandons the player's active assignment, then applies the standard assignment cooldown before their next one.</summary>
    Task AbandonAssignmentAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Claims the player's pending revenge offer: creates a revenge assignment on the chosen candidate (or the most recent by default).</summary>
    Task<AssignmentDto> ClaimRevengeAsync(Guid playerId, Guid gameId, Guid? targetPlayerId, CancellationToken cancellationToken = default);

    /// <summary>Declines the player's pending revenge offer: creates a normal assignment instead.</summary>
    Task<AssignmentDto> ClaimNormalAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);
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
    public async Task<TagSubmissionDto> SubmitTagAsync(
        Guid playerId,
        SubmitTagRequest request,
        CancellationToken cancellationToken = default,
        DateTimeOffset? submittedAt = null)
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

        var now = submittedAt ?? DateTimeOffset.UtcNow;
        if (game.SafeTimeBlocks.Any(block => block.Contains(now)))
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
            request.ConditionId,
            submittedAt: now);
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

        // Rerolling always keeps the assignment's target and revenge flag; only the
        // conditions change. The current conditions are excluded from the draw so a
        // reroll does not hand back the same condition set.
        var targetId = assignment.TargetId;
        var conditions = await ServiceHelpers.CreateConditions(
            game.Id,
            playerId,
            targetId,
            players,
            conditionLibrary,
            cancellationToken,
            assignment.Conditions);
        var target = players.FirstOrDefault(player => player.Id == targetId)
            ?? await ServiceHelpers.RequirePlayerAsync(playerRepository, targetId, cancellationToken);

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
    public async Task<TagSubmissionDto> ConfirmTagAsync(
        Guid playerId,
        Guid tagId,
        CancellationToken cancellationToken = default,
        DateTimeOffset? resolvedAt = null)
    {
        var submission = await RequirePendingAsync(tagId, cancellationToken);
        if (submission.TargetId != playerId)
        {
            throw new UnauthorizedException("Only the target can confirm a tag.");
        }

        return await ConfirmTagCoreAsync(submission, cancellationToken, resolvedAt);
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
        IReadOnlyList<GamePlayer>? scoreMemberships = null;
        Condition? confirmedCondition = null;
        LeadChange? scoreLeadChange = null;

        if (submission.Status == TagStatus.Confirmed)
        {
            scoreGame = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);
            var memberships = await gamePlayerRepository.GetByGameIdAsync(assignment.GameId, cancellationToken);
            scoreMemberships = memberships;
            var hunterMembership = FindMembership(memberships, submission.HunterId);
            var previousLeader = GetLeader(memberships);
            confirmedCondition = assignment.Conditions.FirstOrDefault(item => item.Id == submission.ConditionId);
            var points = scoreGame.BasePointsPerTag
                + (confirmedCondition is null
                    ? 0
                    : scoreGame.ConditionBonuses.GetValueOrDefault(confirmedCondition.Type))
                + submission.BonusPoints;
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
            scoreMemberships = memberships;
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
                confirmedCondition,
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

        if (scoreGame is not null && scoreMemberships is not null)
        {
            await NotifyBehindEpisodesSafelyAsync(scoreGame, scoreMemberships, null, cancellationToken);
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

    private async Task<TagSubmissionDto> ConfirmTagCoreAsync(
        TagSubmission submission,
        CancellationToken cancellationToken,
        DateTimeOffset? resolvedAt = null)
    {
        var assignment = await assignmentRepository.GetByIdAsync(submission.AssignmentId, cancellationToken)
            ?? throw new AssignmentNotFoundException(submission.AssignmentId);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, assignment.GameId, cancellationToken);
        var memberships = await gamePlayerRepository.GetByGameIdAsync(game.Id, cancellationToken);
        var hunterMembership = FindMembership(memberships, submission.HunterId);
        var previousLeader = GetLeader(memberships);
        var condition = assignment.Conditions.First(item => item.Id == submission.ConditionId);
        var now = resolvedAt ?? DateTimeOffset.UtcNow;
        var tagHistory = await LoadTagHistorySafelyAsync(game.Id, cancellationToken);
        var priorTags = tagHistory?.Where(tag => tag.Id != submission.Id).ToArray();

        submission.Confirm(now);
        assignment.Complete();
        // The replacement logic must see the assignment that is being completed right now.
        var resolvedTagHistory = tagHistory is null
            ? null
            : priorTags!.Append(new TagRecord(
                submission.Id,
                assignment.Id,
                submission.HunterId,
                submission.TargetId,
                TagStatus.Confirmed,
                now,
                assignment.AssignedAt,
                assignment.IsRevenge)).ToArray();
        var isBehind = RevengeRules.IsBehind(game, memberships, submission.HunterId);
        var qualifiesForComeback = priorTags is not null
            && RevengeRules.QualifiesForComebackBonus(game, priorTags, submission.HunterId, now);
        submission.SetBonusPoints(RevengeRules.CalculateBonusPoints(
            game,
            isBehind,
            qualifiesForComeback,
            assignment.IsRevenge));
        await tagRepository.UpdateAsync(submission, cancellationToken);
        await assignmentRepository.UpdateAsync(assignment, cancellationToken);

        hunterMembership.AddScore(
            game.BasePointsPerTag
            + game.ConditionBonuses.GetValueOrDefault(condition.Type)
            + submission.BonusPoints);
        var badges = priorTags is null
            ? []
            : RevengeRules.EvaluateBadges(
                game,
                priorTags,
                submission.HunterId,
                submission.TargetId,
                now,
                hunterMembership.Badges.Select(badge => badge.Type).ToArray());
        hunterMembership.AwardBadges(badges, now, submission.TargetId);
        await gamePlayerRepository.UpdateAsync(hunterMembership, cancellationToken);
        var leadChange = FindLeadChange(previousLeader, memberships);
        await RecordTagConfirmedFeedSafelyAsync(
            game,
            submission.HunterId,
            submission.TargetId,
            condition,
            cancellationToken,
            now);
        if (leadChange is not null)
        {
            await RecordLeadChangeFeedSafelyAsync(game, leadChange, cancellationToken, now);
        }

        foreach (var badge in badges)
        {
            await RecordBadgeAwardedFeedSafelyAsync(game, badge, submission.HunterId, submission.TargetId, cancellationToken, now);
        }

        await CreateReplacementAsync(game, submission.HunterId, cancellationToken, memberships, resolvedTagHistory);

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

        await NotifyBehindEpisodesSafelyAsync(game, memberships, resolvedTagHistory, cancellationToken);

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
        if (latest is null || latest.Status is not (AssignmentStatus.Completed or AssignmentStatus.Abandoned))
        {
            return false;
        }

        var membership = await gamePlayerRepository.GetAsync(gameId, hunterId, cancellationToken);
        if (game.AssignmentCooldownMinutes > 0
            && ServiceHelpers.CooldownAnchor(latest, membership)
                + TimeSpan.FromMinutes(game.AssignmentCooldownMinutes) > DateTimeOffset.UtcNow)
        {
            return false;
        }

        return await CreateReplacementCoreAsync(game, hunterId, cancellationToken) is not null;
    }

    /// <inheritdoc />
    public async Task<AssignmentDto?> ForceAssignmentAsync(
        Guid gameId,
        Guid hunterId,
        CancellationToken cancellationToken = default)
    {
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            throw new InvalidGameStateException("Assignments can only be forced while the game is active.");
        }

        var membership = await ServiceHelpers.RequireMembershipAsync(
            gamePlayerRepository, gameId, hunterId, cancellationToken);
        if (await assignmentRepository.GetActiveByHunterIdAsync(gameId, hunterId, cancellationToken) is not null)
        {
            throw new InvalidGameStateException("The player already has an active assignment.");
        }

        if (membership.GrudgeOffer is { } existingOffer && existingOffer.ExpiresAt > DateTimeOffset.UtcNow)
        {
            return null;
        }

        var replacement = await CreateReplacementCoreAsync(game, hunterId, cancellationToken);
        if (replacement is null)
        {
            return null;
        }

        var target = await ServiceHelpers.RequirePlayerAsync(playerRepository, replacement.TargetId, cancellationToken);
        var players = new List<Player>();
        foreach (var activeMembership in (await gamePlayerRepository.GetByGameIdAsync(gameId, cancellationToken))
                     .Where(item => item.IsActive))
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                activeMembership.PlayerId,
                cancellationToken));
        }

        return ServiceHelpers.MapAssignment(
            replacement,
            target,
            players,
            Math.Max(0, game.MaxRerollsPerPlayer - membership.RerollsUsed));
    }

    private async Task<Assignment?> CreateReplacementAsync(
        Game game,
        Guid hunterId,
        CancellationToken cancellationToken,
        IReadOnlyList<GamePlayer>? gameMemberships = null,
        IReadOnlyList<TagRecord>? tagHistory = null)
    {
        if (game.Status != GameStatus.Active)
        {
            return null;
        }

        if (await IsInCooldownAsync(game, hunterId, cancellationToken))
        {
            return null;
        }

        return await CreateReplacementCoreAsync(game, hunterId, cancellationToken, gameMemberships, tagHistory);
    }

    private async Task<bool> IsInCooldownAsync(Game game, Guid hunterId, CancellationToken cancellationToken)
    {
        if (game.AssignmentCooldownMinutes <= 0)
        {
            return false;
        }

        var membership = await gamePlayerRepository.GetAsync(game.Id, hunterId, cancellationToken);
        var latest = await assignmentRepository.GetMostRecentByHunterIdAsync(game.Id, hunterId, cancellationToken);
        return ServiceHelpers.CooldownAnchor(latest, membership)
            + TimeSpan.FromMinutes(game.AssignmentCooldownMinutes) > DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Creates the hunter's next assignment. A hunter who was tagged since their last assignment was
    /// resolved is first offered revenge; the offer is stored on the membership and no assignment is
    /// created until the hunter claims it or the offer expires.
    /// </summary>
    private async Task<Assignment?> CreateReplacementCoreAsync(
        Game game,
        Guid hunterId,
        CancellationToken cancellationToken,
        IReadOnlyList<GamePlayer>? gameMemberships = null,
        IReadOnlyList<TagRecord>? tagHistory = null,
        bool offerGrudge = true)
    {
        if (await assignmentRepository.GetActiveByHunterIdAsync(game.Id, hunterId, cancellationToken) is not null)
        {
            return null;
        }

        gameMemberships ??= await gamePlayerRepository.GetByGameIdAsync(game.Id, cancellationToken);
        var memberships = gameMemberships.Where(item => item.IsActive).ToList();
        if (memberships.Count < 3)
        {
            return null;
        }

        var index = memberships.FindIndex(item => item.PlayerId == hunterId);
        if (index < 0)
        {
            return null;
        }

        var hunterMembership = memberships[index];
        var now = DateTimeOffset.UtcNow;
        if (hunterMembership.GrudgeOffer is { } offer)
        {
            if (offer.ExpiresAt > now)
            {
                // The hunter is still deciding whether to take revenge.
                return null;
            }

            // The offer expired: fall through and create a normal assignment instead.
            hunterMembership.ClearGrudgeOffer();
            await gamePlayerRepository.UpdateAsync(hunterMembership, cancellationToken);
        }
        else if (offerGrudge
            && hunterMembership.IsParticipating
            && await TryOfferGrudgeAsync(game, hunterMembership, memberships, now, tagHistory, cancellationToken))
        {
            return null;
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
                    ServiceHelpers.DescribeConditions(replacement.Conditions, players),
                    players,
                    $"/games/{game.Id}/assignment"),
                cancellationToken);
        }

        await NotifyBehindEpisodesSafelyAsync(game, memberships, tagHistory, cancellationToken);

        return replacement;
    }

    /// <summary>
    /// Offers the hunter revenge on the player who tagged them since their most recent completed assignment
    /// was assigned, including a tag that landed while the hunter held that assignment.
    /// </summary>
    private async Task<bool> TryOfferGrudgeAsync(
        Game game,
        GamePlayer hunterMembership,
        IReadOnlyList<GamePlayer> memberships,
        DateTimeOffset now,
        IReadOnlyList<TagRecord>? tagHistory,
        CancellationToken cancellationToken)
    {
        tagHistory ??= await LoadTagHistorySafelyAsync(game.Id, cancellationToken);
        if (tagHistory is null)
        {
            return false;
        }

        // Revenge is never offered twice in a row: a hunter whose most recent completed assignment
        // was a revenge assignment gets a normal ring assignment instead. The accumulated grudge stays
        // outstanding and can produce a fresh offer after that normal assignment completes.
        if (RevengeRules.FindMostRecentCompletedAssignment(tagHistory, hunterMembership.PlayerId) is { IsRevenge: true })
        {
            return false;
        }

        var grudge = RevengeRules.FindFreshGrudge(tagHistory, hunterMembership.PlayerId);
        if (grudge is null
            || !memberships.Any(membership =>
                membership.PlayerId == grudge.HunterId && membership.IsActive && membership.IsParticipating))
        {
            return false;
        }

        var grudges = RevengeRules.FindOutstandingGrudges(tagHistory, memberships, hunterMembership.PlayerId);
        if (grudges.Count == 0)
        {
            return false;
        }

        var mostRecent = await playerRepository.GetByIdAsync(grudges[0].TaggerId, cancellationToken);
        if (mostRecent is null)
        {
            return false;
        }

        hunterMembership.SetGrudgeOffer(new GrudgeOffer(
            grudges.Select(item => item.TaggerId).ToList(),
            now,
            now.AddHours(game.GrudgeOfferExpiryHours)));
        await gamePlayerRepository.UpdateAsync(hunterMembership, cancellationToken);

        if (grudges.Count == 1)
        {
            await SendNotificationSafelyAsync(
                hunterMembership.PlayerId,
                new PushTemplate(
                    "push.grudgeOffer",
                    new Dictionary<string, string> { ["tagger"] = mostRecent.DisplayName },
                    "Revenge available",
                    $"{mostRecent.DisplayName} tagged you — claim revenge?",
                    $"/games/{game.Id}/assignment"),
                cancellationToken);
        }
        else
        {
            await SendNotificationSafelyAsync(
                hunterMembership.PlayerId,
                new PushTemplate(
                    "push.grudgeOfferMultiple",
                    new Dictionary<string, string>
                    {
                        ["tagger"] = mostRecent.DisplayName,
                        ["count"] = (grudges.Count - 1).ToString(CultureInfo.InvariantCulture)
                    },
                    "Revenge available",
                    $"{mostRecent.DisplayName} and {grudges.Count - 1} others have hunted you.",
                    $"/games/{game.Id}/assignment"),
                cancellationToken);
        }

        return true;
    }

    /// <inheritdoc />
    public async Task<AssignmentDto> SwitchToRevengeAsync(
        Guid playerId,
        Guid gameId,
        Guid? targetPlayerId,
        CancellationToken cancellationToken = default)
    {
        var membership = await ServiceHelpers.RequireMembershipAsync(
            gamePlayerRepository, gameId, playerId, cancellationToken);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            throw new InvalidGameStateException("Assignments can only be switched while the game is active.");
        }

        var assignment = await assignmentRepository.GetActiveByHunterIdAsync(gameId, playerId, cancellationToken)
            ?? throw new AssignmentNotFoundException(playerId);
        if (assignment.IsRevenge)
        {
            throw new InvalidGameStateException("This assignment is already a revenge assignment.");
        }

        var memberships = await gamePlayerRepository.GetByGameIdAsync(gameId, cancellationToken);
        if (!RevengeRules.IsBehind(game, memberships, playerId))
        {
            throw new InvalidGameStateException("Only players behind the leader can switch to revenge.");
        }

        if (await GetPendingOutgoingTagAsync(playerId, gameId, cancellationToken) is not null)
        {
            throw new InvalidGameStateException("You cannot switch to revenge while you have a pending outgoing tag.");
        }

        var grudges = RevengeRules.FindOutstandingGrudges(
            await TagHistory.LoadAsync(assignmentRepository, tagRepository, gameId, cancellationToken),
            memberships,
            playerId);
        if (grudges.Count == 0)
        {
            throw new InvalidGameStateException("Nobody owes you a tag-back.");
        }

        var taggerId = targetPlayerId ?? grudges[0].TaggerId;
        if (!grudges.Any(grudge => grudge.TaggerId == taggerId))
        {
            throw new InvalidGameStateException("That player is not a candidate for revenge.");
        }

        var activeMemberships = memberships.Where(item => item.IsActive).ToList();
        var players = new List<Player>(activeMemberships.Count);
        foreach (var activeMembership in activeMemberships)
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                activeMembership.PlayerId,
                cancellationToken));
        }

        var tagger = players.Single(player => player.Id == taggerId);
        var conditions = await ServiceHelpers.CreateConditions(
            game.Id,
            playerId,
            taggerId,
            players,
            conditionLibrary,
            cancellationToken);
        assignment.SwitchToRevenge(taggerId, conditions);
        await assignmentRepository.UpdateAsync(assignment, cancellationToken);
        await gameEventNotifier.AssignmentChangedAsync(game.Id.ToString(), playerId.ToString(), cancellationToken);

        return ServiceHelpers.MapAssignment(
            assignment,
            tagger,
            players,
            Math.Max(0, game.MaxRerollsPerPlayer - membership.RerollsUsed));
    }

    /// <inheritdoc />
    public async Task AbandonAssignmentAsync(
        Guid playerId,
        Guid gameId,
        CancellationToken cancellationToken = default)
    {
        var membership = await ServiceHelpers.RequireMembershipAsync(
            gamePlayerRepository, gameId, playerId, cancellationToken);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            throw new InvalidGameStateException("Assignments can only be abandoned while the game is active.");
        }

        var assignment = await assignmentRepository.GetActiveByHunterIdAsync(gameId, playerId, cancellationToken)
            ?? throw new AssignmentNotFoundException(playerId);

        if (await GetPendingOutgoingTagAsync(playerId, gameId, cancellationToken) is not null)
        {
            throw new InvalidGameStateException("You cannot abandon your assignment while you have a pending outgoing tag.");
        }

        assignment.Abandon();
        membership.MarkAbandoned(DateTimeOffset.UtcNow);
        await assignmentRepository.UpdateAsync(assignment, cancellationToken);
        await gamePlayerRepository.UpdateAsync(membership, cancellationToken);
        await gameEventNotifier.AssignmentChangedAsync(game.Id.ToString(), playerId.ToString(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<AssignmentDto> ClaimRevengeAsync(
        Guid playerId,
        Guid gameId,
        Guid? targetPlayerId,
        CancellationToken cancellationToken = default)
    {
        var (game, membership, offer) = await RequireClaimableOfferAsync(playerId, gameId, cancellationToken);
        if (offer.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            throw new InvalidGameStateException("The revenge offer has expired.");
        }

        var taggerId = targetPlayerId ?? offer.CandidatePlayerIds.FirstOrDefault();
        if (taggerId == Guid.Empty || !offer.CandidatePlayerIds.Contains(taggerId))
        {
            throw new InvalidGameStateException("That player is not a candidate for revenge.");
        }

        var memberships = (await gamePlayerRepository.GetByGameIdAsync(gameId, cancellationToken))
            .Where(item => item.IsActive)
            .ToList();
        if (memberships.Count < 3)
        {
            throw new InvalidGameStateException("At least three active players are required.");
        }

        var players = new List<Player>(memberships.Count);
        foreach (var activeMembership in memberships)
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                activeMembership.PlayerId,
                cancellationToken));
        }

        var tagger = players.FirstOrDefault(player => player.Id == taggerId)
            ?? throw new InvalidGameStateException("The player you could take revenge on is no longer in the game.");
        var conditions = await ServiceHelpers.CreateConditions(
            game.Id,
            playerId,
            tagger.Id,
            players,
            conditionLibrary,
            cancellationToken);
        var assignment = Assignment.Create(game.Id, playerId, tagger.Id, conditions, isRevenge: true);

        membership.ClearGrudgeOffer();
        await gamePlayerRepository.UpdateAsync(membership, cancellationToken);
        await assignmentRepository.AddAsync(assignment, cancellationToken);
        await gameEventNotifier.AssignmentChangedAsync(game.Id.ToString(), playerId.ToString(), cancellationToken);

        return ServiceHelpers.MapAssignment(
            assignment,
            tagger,
            players,
            Math.Max(0, game.MaxRerollsPerPlayer - membership.RerollsUsed));
    }

    /// <inheritdoc />
    public async Task<AssignmentDto> ClaimNormalAsync(
        Guid playerId,
        Guid gameId,
        CancellationToken cancellationToken = default)
    {
        var (game, membership, _) = await RequireClaimableOfferAsync(playerId, gameId, cancellationToken);
        membership.ClearGrudgeOffer();
        await gamePlayerRepository.UpdateAsync(membership, cancellationToken);

        var replacement = await CreateReplacementCoreAsync(
                game, playerId, cancellationToken, offerGrudge: false)
            ?? throw new InvalidGameStateException("No assignment could be created.");
        var target = await ServiceHelpers.RequirePlayerAsync(playerRepository, replacement.TargetId, cancellationToken);
        var players = new List<Player>();
        foreach (var activeMembership in (await gamePlayerRepository.GetByGameIdAsync(gameId, cancellationToken))
                     .Where(item => item.IsActive))
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                activeMembership.PlayerId,
                cancellationToken));
        }

        return ServiceHelpers.MapAssignment(
            replacement,
            target,
            players,
            Math.Max(0, game.MaxRerollsPerPlayer - membership.RerollsUsed));
    }

    private async Task<(Game Game, GamePlayer Membership, GrudgeOffer Offer)> RequireClaimableOfferAsync(
        Guid playerId,
        Guid gameId,
        CancellationToken cancellationToken)
    {
        var membership = await ServiceHelpers.RequireMembershipAsync(
            gamePlayerRepository, gameId, playerId, cancellationToken);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        if (game.Status != GameStatus.Active)
        {
            throw new InvalidGameStateException("Revenge offers can only be claimed while the game is active.");
        }

        if (membership.GrudgeOffer is not { } offer)
        {
            throw new InvalidGameStateException("There is no revenge offer to claim.");
        }

        if (await assignmentRepository.GetActiveByHunterIdAsync(gameId, playerId, cancellationToken) is not null)
        {
            throw new InvalidGameStateException("You already have an active assignment.");
        }

        return (game, membership, offer);
    }

    /// <summary>
    /// Notifies players who just fell behind and can switch their assignment to revenge. A player is
    /// notified once per behind episode: the flag is cleared whenever the player is not behind.
    /// </summary>
    private async Task NotifyBehindEpisodesSafelyAsync(
        Game game,
        IReadOnlyList<GamePlayer> memberships,
        IReadOnlyList<TagRecord>? tagHistory,
        CancellationToken cancellationToken)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var membership in memberships)
            {
                var isBehind = RevengeRules.IsBehind(game, memberships, membership.PlayerId);
                if (!RevengeRules.ShouldNotifyBehind(isBehind, membership.BehindNotifiedAt))
                {
                    if (RevengeRules.HasBehindEpisodeEnded(isBehind, membership.BehindNotifiedAt))
                    {
                        membership.ClearBehindNotified();
                        await gamePlayerRepository.UpdateAsync(membership, cancellationToken);
                    }

                    continue;
                }

                // The behind push advertises switching to revenge, which is only available once the game
                // has been running for at least the comeback window. A player who falls behind in a young
                // game is not notified yet.
                if (!RevengeRules.IsComebackWindowElapsed(game, now))
                {
                    continue;
                }

                var active = await assignmentRepository.GetActiveByHunterIdAsync(game.Id, membership.PlayerId, cancellationToken);
                if (active is null || active.IsRevenge)
                {
                    continue;
                }

                tagHistory ??= await LoadTagHistorySafelyAsync(game.Id, cancellationToken);
                if (tagHistory is null)
                {
                    return;
                }

                var taggerId = RevengeRules.FindMostRecentTagOn(tagHistory, membership.PlayerId)?.HunterId;
                if (taggerId is null
                    || !memberships.Any(item => item.PlayerId == taggerId && item.IsActive && item.IsParticipating))
                {
                    continue;
                }

                var tagger = await playerRepository.GetByIdAsync(taggerId.Value, cancellationToken);
                if (tagger is null)
                {
                    continue;
                }

                var gapTags = RevengeRules.ToTagCount(
                    game,
                    RevengeRules.GetLeaderGap(game, memberships, membership.PlayerId));
                membership.MarkBehindNotified(now);
                await gamePlayerRepository.UpdateAsync(membership, cancellationToken);
                await SendNotificationSafelyAsync(
                    membership.PlayerId,
                    new PushTemplate(
                        "push.behind",
                        new Dictionary<string, string>
                        {
                            ["tagger"] = tagger.DisplayName,
                            ["tags"] = gapTags.ToString(CultureInfo.InvariantCulture)
                        },
                        "You're behind",
                        $"You're {gapTags} tags behind the leader — switch to revenge on {tagger.DisplayName}?",
                        $"/games/{game.Id}/assignment"),
                    cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Notifying behind episodes for game {GameId} failed.", game.Id);
        }
    }

    private async Task<IReadOnlyList<TagRecord>?> LoadTagHistorySafelyAsync(
        Guid gameId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await TagHistory.LoadAsync(assignmentRepository, tagRepository, gameId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Loading the tag history of game {GameId} failed.", gameId);
            return null;
        }
    }

    private async Task RecordTagConfirmedFeedSafelyAsync(
        Game game,
        Guid hunterPlayerId,
        Guid targetPlayerId,
        Condition? condition,
        CancellationToken cancellationToken,
        DateTimeOffset? occurredAt = null)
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
            var (conditionEnglish, conditionDutch) = await DescribeConditionPairAsync(condition, cancellationToken);
            await feedService.RecordTagConfirmedAsync(
                game.Id,
                hunter.Id,
                hunter.DisplayName,
                target.Id,
                target.DisplayName,
                conditionEnglish,
                conditionDutch,
                game.CreatedAt,
                occurredAt,
                cancellationToken);
        }, cancellationToken);
    }

    private async Task<(string English, string Dutch)> DescribeConditionPairAsync(
        Condition? condition,
        CancellationToken cancellationToken)
    {
        if (condition is null)
        {
            return ("the required condition", "de vereiste voorwaarde");
        }

        string? specificPersonName = null;
        if (condition is WithSpecificPersonCondition { TargetPersonId: Guid personId })
        {
            var person = await playerRepository.GetByIdAsync(personId, cancellationToken);
            specificPersonName = person?.DisplayName;
        }

        return (
            ConditionDescriptions.English(condition, specificPersonName),
            ConditionDescriptions.Dutch(condition, specificPersonName));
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
                cancellationToken: cancellationToken);
        }, cancellationToken);
    }

    private async Task RecordBadgeAwardedFeedSafelyAsync(
        Game game,
        BadgeType badge,
        Guid hunterPlayerId,
        Guid targetPlayerId,
        CancellationToken cancellationToken,
        DateTimeOffset? occurredAt = null)
    {
        await RecordFeedSafelyAsync(FeedEventType.BadgeAwarded, game.Id, async () =>
        {
            var hunter = await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                hunterPlayerId,
                cancellationToken);
            var target = await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                targetPlayerId,
                cancellationToken);
            await feedService.RecordBadgeAwardedAsync(
                game.Id,
                badge,
                hunter.Id,
                hunter.DisplayName,
                target.Id,
                target.DisplayName,
                game.CreatedAt,
                occurredAt,
                cancellationToken);
        }, cancellationToken);
    }

    private async Task RecordLeadChangeFeedSafelyAsync(
        Game game,
        LeadChange leadChange,
        CancellationToken cancellationToken,
        DateTimeOffset? occurredAt = null)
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
                occurredAt,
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
