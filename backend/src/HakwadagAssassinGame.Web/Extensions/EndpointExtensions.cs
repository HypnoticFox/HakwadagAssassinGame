using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using HakwadagAssassinGame.Infrastructure.Services;
using HakwadagAssassinGame.Infrastructure.Realtime;
using HakwadagAssassinGame.Web.Middleware;
using Microsoft.Extensions.Options;
using System.Net.Http.Json;

namespace HakwadagAssassinGame.Web.Extensions;

/// <summary>Marks minimal API endpoints that require an authenticated player.</summary>
public sealed class RequirePlayerMetadata
{
}

/// <summary>Extensions for declaring authenticated minimal API endpoints.</summary>
public static class EndpointExtensions
{
    /// <summary>Registers all HTTP and realtime endpoints for the application.</summary>
    public static void MapEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/send-otp", async (SendOtpRequest request, IAuthService service, CancellationToken cancellationToken) =>
        {
            await service.SendOtpAsync(request.Email, cancellationToken);
            return Results.Ok();
        });
        auth.MapPost("/verify-otp", async (VerifyOtpRequest request, IAuthService service, CancellationToken cancellationToken) =>
        {
            var response = await service.VerifyOtpAsync(request.Email, request.Code, cancellationToken);
            return Results.Ok(new { token = response.Token, player = response.Player });
        });
        auth.MapGet("/me", (HttpContext context) =>
            Results.Ok(context.GetAuthenticatedPlayer())).RequirePlayer();
        auth.MapPut("/me", async (HttpContext context, UpdatePlayerRequest request, IPlayerRepository playerRepository, CancellationToken cancellationToken) =>
        {
            var displayName = request.DisplayName?.Trim();
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return Results.BadRequest(new { error = "Display name cannot be empty." });
            }

            var player = await playerRepository.GetByIdAsync(context.GetAuthenticatedPlayer().Id, cancellationToken);
            if (player is null)
            {
                return Results.NotFound(new { error = "Player not found." });
            }

            player.ChangeDisplayName(displayName);
            await playerRepository.UpdateAsync(player, cancellationToken);
            return Results.Ok(PlayerDto.FromEntity(player));
        }).RequirePlayer();

        var push = app.MapGroup("/api/push");
        push.MapGet("/vapid-public-key", (IOptions<PushVapidOptions> options) =>
        {
            var vapidOptions = options.Value;
            if (!vapidOptions.IsConfigured)
            {
                return Results.Problem(
                    title: "Push notifications are not configured.",
                    detail: "Configure Push:Vapid:Subject, Push:Vapid:PublicKey, and Push:Vapid:PrivateKey.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Ok(new { publicKey = vapidOptions.PublicKey });
        });
        push.MapPost("/subscribe", async (
            HttpContext context,
            PushSubscriptionDto subscription,
            IPushNotificationService service,
            CancellationToken cancellationToken) =>
        {
            await service.RegisterSubscriptionAsync(
                context.GetRequiredPlayerId(),
                subscription,
                cancellationToken);
            return Results.NoContent();
        }).RequirePlayer();
        push.MapDelete("/subscribe", async (
            HttpContext context,
            string endpoint,
            IPushNotificationService service,
            CancellationToken cancellationToken) =>
        {
            await service.UnsubscribeAsync(
                context.GetRequiredPlayerId(),
                endpoint,
                cancellationToken);
            return Results.NoContent();
        }).RequirePlayer();

        var games = app.MapGroup("/api/games").RequirePlayer();
        games.MapPost("", async (HttpContext context, CreateGameRequest request, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.CreateGameAsync(context.GetRequiredPlayerId(), request, cancellationToken);
            return Results.Created($"/api/games/{game.Id}", game);
        });
        games.MapGet("", async (HttpContext context, IGameService service, CancellationToken cancellationToken) =>
        {
            var games = await service.GetMyGamesAsync(context.GetRequiredPlayerId(), cancellationToken);
            return Results.Ok(games);
        });
        games.MapGet("/lookup/{inviteCode}", async (string inviteCode, IGameRepository gameRepo, CancellationToken cancellationToken) =>
        {
            var game = await gameRepo.GetByInviteCodeAsync(inviteCode.Trim(), cancellationToken);
            if (game is null)
            {
                return Results.NotFound(new { error = "Game not found." });
            }
            return Results.Ok(new { id = game.Id, name = game.Name, status = game.Status });
        });
        games.MapGet("/{gameId:guid}", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.GetGameAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok(game);
        });
        games.MapGet("/{gameId:guid}/players", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var players = await service.GetPlayersAsync(gameId, cancellationToken);
            return Results.Ok(players);
        });
        games.MapGet("/{gameId:guid}/feed", async (
            HttpContext context,
            Guid gameId,
            string? before,
            int? limit,
            IGamePlayerRepository gamePlayerRepository,
            IFeedService feedService,
            CancellationToken cancellationToken) =>
        {
            var membership = await gamePlayerRepository.GetAsync(
                gameId,
                context.GetRequiredPlayerId(),
                cancellationToken);
            if (membership is null)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            var pageSize = limit ?? FeedService.DefaultPageSize;
            if (pageSize is < 1 or > FeedService.MaximumPageSize)
            {
                return Results.BadRequest(new { error = $"The feed limit must be between 1 and {FeedService.MaximumPageSize}." });
            }

            var page = await feedService.GetPageAsync(gameId, before, pageSize, cancellationToken);
            return Results.Ok(page);
        });
        games.MapPost("/join/{inviteCode}", async (HttpContext context, string inviteCode, JoinGameRequest request, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.JoinGameAsync(context.GetRequiredPlayerId(), inviteCode, request, cancellationToken);
            return Results.Ok(game);
        });
        games.MapPost("/{gameId:guid}/start", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.StartGameAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok(game);
        });
        games.MapPost("/{gameId:guid}/end", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.EndGameAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok(game);
        });
        games.MapDelete("/{gameId:guid}", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            await service.DeleteGameAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.NoContent();
        });
        games.MapPost("/{gameId:guid}/hide", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.SetGameHiddenAsync(context.GetRequiredPlayerId(), gameId, true, cancellationToken);
            return Results.Ok(game);
        });
        games.MapPost("/{gameId:guid}/unhide", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.SetGameHiddenAsync(context.GetRequiredPlayerId(), gameId, false, cancellationToken);
            return Results.Ok(game);
        });
        games.MapPost("/{gameId:guid}/leave", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            await service.LeaveGameAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok();
        });
        games.MapPost("/{gameId:guid}/rejoin", async (HttpContext context, Guid gameId, IGameService service, CancellationToken cancellationToken) =>
        {
            var game = await service.RejoinGameAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok(game);
        });
        games.MapPut("/{gameId:guid}/participation", async (HttpContext context, Guid gameId, SetParticipationRequest request, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.SetParticipationAsync(context.GetRequiredPlayerId(), gameId, request.IsParticipating, cancellationToken);
            return Results.Ok();
        });

        var assignments = games.MapGroup("/{gameId:guid}/assignments");
        assignments.MapGet("/me", async (HttpContext context, Guid gameId, IAssignmentService service, CancellationToken cancellationToken) =>
        {
            var assignment = await service.GetMyAssignmentAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok(assignment);
        });
        assignments.MapGet("/next-availability", async (HttpContext context, Guid gameId, IAssignmentService service, CancellationToken cancellationToken) =>
        {
            var availability = await service.GetNextAvailabilityAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return Results.Ok(availability);
        });

        games.MapPost("/{gameId:guid}/assignment/reroll", async (
            HttpContext context,
            Guid gameId,
            ITagService service,
            CancellationToken cancellationToken) =>
        {
            var assignment = await service.RerollConditionsAsync(
                context.GetRequiredPlayerId(),
                gameId,
                cancellationToken);
            return Results.Ok(assignment);
        });

        games.MapPost("/{gameId:guid}/assignment/switch-to-revenge", async (
            HttpContext context,
            Guid gameId,
            ITagService service,
            CancellationToken cancellationToken) =>
        {
            var request = await ReadOptionalRevengeTargetAsync(context, cancellationToken);
            var assignment = await service.SwitchToRevengeAsync(
                context.GetRequiredPlayerId(),
                gameId,
                request?.TargetPlayerId,
                cancellationToken);
            return Results.Ok(assignment);
        });

        games.MapPost("/{gameId:guid}/assignment/claim-revenge", async (
            HttpContext context,
            Guid gameId,
            ITagService service,
            CancellationToken cancellationToken) =>
        {
            var request = await ReadOptionalRevengeTargetAsync(context, cancellationToken);
            var assignment = await service.ClaimRevengeAsync(
                context.GetRequiredPlayerId(),
                gameId,
                request?.TargetPlayerId,
                cancellationToken);
            return Results.Ok(assignment);
        });

        games.MapPost("/{gameId:guid}/assignment/claim-normal", async (
            HttpContext context,
            Guid gameId,
            ITagService service,
            CancellationToken cancellationToken) =>
        {
            var assignment = await service.ClaimNormalAsync(
                context.GetRequiredPlayerId(),
                gameId,
                cancellationToken);
            return Results.Ok(assignment);
        });

        games.MapPost("/{gameId:guid}/assignment/abandon", async (
            HttpContext context,
            Guid gameId,
            ITagService service,
            CancellationToken cancellationToken) =>
        {
            await service.AbandonAssignmentAsync(
                context.GetRequiredPlayerId(),
                gameId,
                cancellationToken);
            return Results.NoContent();
        });

        var tag = games.MapGroup("/{gameId:guid}/tag");
        tag.MapPost("", async (HttpContext context, Guid gameId, SubmitTagRequest request, ITagService service, CancellationToken cancellationToken) =>
        {
            var tagSubmission = await service.SubmitTagAsync(context.GetRequiredPlayerId(), request, cancellationToken);
            return Results.Created($"/api/games/{gameId}/tag/{tagSubmission.Id}", tagSubmission);
        });
        tag.MapGet("/pending", async (HttpContext context, Guid gameId, ITagService service, CancellationToken cancellationToken) =>
        {
            var tagSubmission = await service.GetPendingTagAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return tagSubmission is null ? Results.NotFound() : Results.Ok(tagSubmission);
        });
        tag.MapGet("/outgoing", async (HttpContext context, Guid gameId, ITagService service, CancellationToken cancellationToken) =>
        {
            var tagSubmission = await service.GetPendingOutgoingTagAsync(context.GetRequiredPlayerId(), gameId, cancellationToken);
            return tagSubmission is null ? Results.NotFound() : Results.Ok(tagSubmission);
        });
        tag.MapPost("/{tagId:guid}/confirm", async (HttpContext context, Guid tagId, ITagService service, CancellationToken cancellationToken) =>
        {
            var tagSubmission = await service.ConfirmTagAsync(context.GetRequiredPlayerId(), tagId, cancellationToken);
            return Results.Ok(tagSubmission);
        });
        tag.MapPost("/{tagId:guid}/deny", async (HttpContext context, Guid tagId, ITagService service, CancellationToken cancellationToken) =>
        {
            var tagSubmission = await service.DenyTagAsync(context.GetRequiredPlayerId(), tagId, cancellationToken);
            return Results.Ok(tagSubmission);
        });
        tag.MapPost("/{tagId:guid}/void", async (HttpContext context, Guid tagId, ITagService service, CancellationToken cancellationToken) =>
        {
            var tagSubmission = await service.VoidTagAsync(context.GetRequiredPlayerId(), tagId, cancellationToken);
            return Results.Ok(tagSubmission);
        });

        var leaderboard = games.MapGroup("/{gameId:guid}/leaderboard");
        leaderboard.MapGet("", async (Guid gameId, ILeaderboardService service, CancellationToken cancellationToken) =>
        {
            var leaderboard = await service.GetLeaderboardAsync(gameId, cancellationToken);
            return Results.Ok(leaderboard);
        });

        var admins = games.MapGroup("/{gameId:guid}/admins");
        admins.MapPost("", async (HttpContext context, Guid gameId, AddAdminRequest request, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.AddCoAdminAsync(context.GetRequiredPlayerId(), gameId, request.PlayerId, cancellationToken);
            return Results.Ok();
        });
        admins.MapDelete("/{playerId:guid}", async (HttpContext context, Guid gameId, Guid playerId, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.RemoveCoAdminAsync(context.GetRequiredPlayerId(), gameId, playerId, cancellationToken);
            return Results.Ok();
        });

        var safeTimes = games.MapGroup("/{gameId:guid}/safe-times");
        safeTimes.MapPost("", async (HttpContext context, Guid gameId, AddSafeTimeBlockRequest request, IAdminService service, CancellationToken cancellationToken) =>
        {
            var blockId = await service.AddSafeTimeBlockAsync(context.GetRequiredPlayerId(), gameId, request, cancellationToken);
            return Results.Created($"/api/games/{gameId}/safe-times/{blockId}", new { blockId });
        });
        safeTimes.MapDelete("/{blockId:guid}", async (HttpContext context, Guid gameId, Guid blockId, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.RemoveSafeTimeBlockAsync(context.GetRequiredPlayerId(), gameId, blockId, cancellationToken);
            return Results.Ok();
        });

        var conditions = games.MapGroup("/{gameId:guid}/conditions");
        conditions.MapPost("", async (HttpContext context, Guid gameId, AddCustomConditionRequest request, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.AddCustomConditionAsync(context.GetRequiredPlayerId(), gameId, request, cancellationToken);
            return Results.Created($"/api/games/{gameId}/conditions", null);
        });

        var duration = games.MapGroup("/{gameId:guid}/duration");
        duration.MapPut("", async (HttpContext context, Guid gameId, UpdateDurationRequest request, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.UpdateDurationAsync(context.GetRequiredPlayerId(), gameId, request, cancellationToken);
            return Results.Ok();
        });
        duration.MapPost("/extend", async (HttpContext context, Guid gameId, ExtendDurationRequest request, IAdminService service, CancellationToken cancellationToken) =>
        {
            await service.ExtendDurationAsync(context.GetRequiredPlayerId(), gameId, request, cancellationToken);
            return Results.Ok();
        });

        var adminSettings = games.MapGroup("/{gameId:guid}/admin");
        adminSettings.MapPut("/confirmation-timeout", async (HttpContext context, Guid gameId, UpdateConfirmationTimeoutRequest request, IAdminService service, IGameService gameService, CancellationToken cancellationToken) =>
        {
            var playerId = context.GetRequiredPlayerId();
            await service.UpdateConfirmationTimeoutAsync(playerId, gameId, request, cancellationToken);
            return Results.Ok(await gameService.GetGameAsync(playerId, gameId, cancellationToken));
        });
        adminSettings.MapPut("/assignment-cooldown", async (HttpContext context, Guid gameId, UpdateAssignmentCooldownRequest request, IAdminService service, IGameService gameService, CancellationToken cancellationToken) =>
        {
            var playerId = context.GetRequiredPlayerId();
            await service.UpdateAssignmentCooldownAsync(playerId, gameId, request, cancellationToken);
            return Results.Ok(await gameService.GetGameAsync(playerId, gameId, cancellationToken));
        });
        adminSettings.MapPut("/pre-start-settings", async (HttpContext context, Guid gameId, UpdatePreStartSettingsRequest request, IAdminService service, IGameService gameService, CancellationToken cancellationToken) =>
        {
            var playerId = context.GetRequiredPlayerId();
            await service.UpdatePreStartSettingsAsync(playerId, gameId, request, cancellationToken);
            return Results.Ok(await gameService.GetGameAsync(playerId, gameId, cancellationToken));
        });

        // Dev-only testing endpoints — not available in production.
        if (app.Environment.IsDevelopment())
        {
            app.MapPost("/api/auth/dev-login", async (DevLoginRequest request, IDevSeedService service, CancellationToken cancellationToken) =>
            {
                var response = await service.DevLoginAsync(request, cancellationToken);
                return Results.Ok(new { token = response.Token, player = response.Player });
            });

            app.MapPost("/api/dev/seed-game", async (SeedGameRequest request, IDevSeedService service, CancellationToken cancellationToken) =>
            {
                var response = await service.SeedGameAsync(request, cancellationToken);
                return Results.Ok(response);
            });

            // ── Dev Dashboard — Game list ──────────────────────────────────────

            app.MapGet("/api/dev/games", async (
                IGameRepository gameRepo,
                IGamePlayerRepository gamePlayerRepo,
                CancellationToken ct) =>
            {
                var games = await gameRepo.GetAllAsync(ct);
                var result = new List<DevGameSummaryDto>(games.Count);
                foreach (var game in games)
                {
                    var memberships = await gamePlayerRepo.GetByGameIdAsync(game.Id, ct);
                    result.Add(new DevGameSummaryDto(
                        game.Id,
                        game.Name,
                        game.InviteCode,
                        game.Status,
                        memberships.Count(m => m.IsActive),
                        game.CreatedAt,
                        game.ScheduledEndAt));
                }

                return Results.Ok(result);
            });

            var devGames = app.MapGroup("/api/dev/games/{gameId:guid}");

            // ── Dev Dashboard — Players in a game ──────────────────────────────

            devGames.MapGet("/players", async (
                Guid gameId,
                IGameRepository gameRepo,
                IGamePlayerRepository gamePlayerRepo,
                IPlayerRepository playerRepo,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var memberships = await gamePlayerRepo.GetByGameIdAsync(gameId, ct);
                var result = new List<DevPlayerInGameDto>(memberships.Count);
                foreach (var membership in memberships)
                {
                    var player = await playerRepo.GetByIdAsync(membership.PlayerId, ct);
                    result.Add(new DevPlayerInGameDto(
                        membership.PlayerId,
                        player?.Email ?? "unknown",
                        player?.DisplayName ?? "unknown",
                        membership.Role,
                        membership.Score,
                        membership.IsActive,
                        membership.IsParticipating));
                }

                return Results.Ok(result);
            });

            // ── Dev Dashboard — Assignments in a game ──────────────────────────

            devGames.MapGet("/assignments", async (
                Guid gameId,
                IGameRepository gameRepo,
                IAssignmentRepository assignmentRepo,
                IGamePlayerRepository gamePlayerRepo,
                IPlayerRepository playerRepo,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var memberships = await gamePlayerRepo.GetByGameIdAsync(gameId, ct);
                var players = new List<Player>(memberships.Count);
                foreach (var membership in memberships)
                {
                    var player = await playerRepo.GetByIdAsync(membership.PlayerId, ct);
                    if (player is not null)
                    {
                        players.Add(player);
                    }
                }

                var assignments = await assignmentRepo.GetByGameIdAsync(gameId, ct);
                var result = new List<DevAssignmentDto>(assignments.Count);
                foreach (var assignment in assignments)
                {
                    var hunter = players.FirstOrDefault(player => player.Id == assignment.HunterId);
                    var target = players.FirstOrDefault(player => player.Id == assignment.TargetId);
                    result.Add(new DevAssignmentDto(
                        assignment.Id,
                        assignment.HunterId,
                        hunter?.DisplayName ?? "unknown",
                        assignment.TargetId,
                        target?.DisplayName ?? "unknown",
                        assignment.Status,
                        assignment.AssignedAt,
                        assignment.Conditions.Select(condition => ServiceHelpers.MapCondition(condition, players)).ToList()));
                }

                return Results.Ok(result);
            });

            // ── Dev Dashboard — Tag submissions in a game ──────────────────────

            devGames.MapGet("/tags", async (
                Guid gameId,
                IGameRepository gameRepo,
                IAssignmentRepository assignmentRepo,
                ITagSubmissionRepository tagSubmissionRepo,
                IPlayerRepository playerRepo,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var assignments = await assignmentRepo.GetByGameIdAsync(gameId, ct);
                var result = new List<DevTagSubmissionDto>();
                foreach (var assignment in assignments)
                {
                    var tags = await tagSubmissionRepo.GetByAssignmentIdAsync(assignment.Id, ct);
                    foreach (var tag in tags)
                    {
                        var hunter = await playerRepo.GetByIdAsync(tag.HunterId, ct);
                        var target = await playerRepo.GetByIdAsync(tag.TargetId, ct);
                        result.Add(new DevTagSubmissionDto(
                            tag.Id,
                            tag.AssignmentId,
                            tag.HunterId,
                            hunter?.DisplayName ?? "unknown",
                            tag.TargetId,
                            target?.DisplayName ?? "unknown",
                            tag.Status,
                            tag.SubmittedAt,
                            tag.ResolvedAt));
                    }
                }

                return Results.Ok(result);
            });

            // ── Dev Quick-Action — Submit tag on behalf of a player ───────────

            devGames.MapPost("/submit-tag", async (
                Guid gameId,
                DevSubmitTagRequest request,
                IGameRepository gameRepo,
                IPlayerRepository playerRepo,
                IAssignmentRepository assignmentRepo,
                ITagService tagService,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var player = await playerRepo.GetByIdAsync(request.PlayerId, ct);
                if (player is null)
                {
                    return Results.NotFound(new { error = "Player not found." });
                }

                if (request.SubmittedAt is DateTimeOffset submittedAt)
                {
                    var assignment = await assignmentRepo.GetByIdAsync(request.AssignmentId, ct);
                    if (assignment is not null)
                    {
                        await BackdateAssignmentsForTagAsync(
                            assignmentRepo,
                            assignment,
                            assignment.TargetId,
                            submittedAt,
                            ct);
                    }
                }

                var result = await tagService.SubmitTagAsync(
                    request.PlayerId,
                    new SubmitTagRequest(request.AssignmentId, request.ConditionId),
                    cancellationToken: ct,
                    submittedAt: request.SubmittedAt);
                return Results.Ok(result);
            });

            // ── Dev Quick-Action — Backdated tag (submit + optional confirm) ──

            devGames.MapPost("/backdated-tag", async (
                Guid gameId,
                DevBackdatedTagRequest request,
                IGameRepository gameRepo,
                IPlayerRepository playerRepo,
                IAssignmentRepository assignmentRepo,
                ITagService tagService,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var hunter = await playerRepo.GetByIdAsync(request.HunterId, ct);
                if (hunter is null)
                {
                    return Results.NotFound(new { error = "Hunter not found." });
                }

                var target = await playerRepo.GetByIdAsync(request.TargetId, ct);
                if (target is null)
                {
                    return Results.NotFound(new { error = "Target not found." });
                }

                if (request.ResolvedAt is DateTimeOffset resolvedAtValue && resolvedAtValue < request.SubmittedAt)
                {
                    return Results.BadRequest(new { error = "The resolution time cannot be earlier than the submission time." });
                }

                var assignment = await assignmentRepo.GetActiveByHunterIdAsync(gameId, request.HunterId, ct);
                if (assignment is null)
                {
                    return Results.BadRequest(new { error = "The hunter has no active assignment in this game." });
                }

                if (assignment.TargetId != request.TargetId)
                {
                    return Results.BadRequest(new { error = "The hunter's active assignment targets another player." });
                }

                var conditionId = request.ConditionId ?? assignment.Conditions[0].Id;
                await BackdateAssignmentsForTagAsync(
                    assignmentRepo,
                    assignment,
                    request.TargetId,
                    request.SubmittedAt,
                    ct);

                var submission = await tagService.SubmitTagAsync(
                    request.HunterId,
                    new SubmitTagRequest(assignment.Id, conditionId),
                    cancellationToken: ct,
                    submittedAt: request.SubmittedAt);
                if (request.AutoConfirm is false)
                {
                    return Results.Ok(submission);
                }

                var result = await tagService.ConfirmTagAsync(
                    request.TargetId,
                    submission.Id,
                    cancellationToken: ct,
                    resolvedAt: request.ResolvedAt ?? request.SubmittedAt.AddMinutes(1));
                return Results.Ok(result);
            });

            // ── Dev Quick-Action — Confirm a tag ──────────────────────────────

            app.MapPost("/api/dev/tags/{tagId:guid}/confirm", async (
                HttpContext context,
                Guid tagId,
                ITagSubmissionRepository tagSubmissionRepo,
                ITagService tagService,
                CancellationToken ct) =>
            {
                var submission = await tagSubmissionRepo.GetByIdAsync(tagId, ct);
                if (submission is null)
                {
                    return Results.NotFound(new { error = "Tag submission not found." });
                }

                DateTimeOffset? resolvedAt = null;
                if (context.Request.HasJsonContentType()
                    && (context.Request.ContentLength is null or > 0))
                {
                    var request = await context.Request.ReadFromJsonAsync<DevConfirmTagRequest>(ct);
                    resolvedAt = request?.ResolvedAt;
                }

                var result = await tagService.ConfirmTagAsync(
                    submission.TargetId,
                    tagId,
                    cancellationToken: ct,
                    resolvedAt: resolvedAt);
                return Results.Ok(result);
            });

            // ── Dev Quick-Action — Deny a tag ─────────────────────────────────

            app.MapPost("/api/dev/tags/{tagId:guid}/deny", async (
                Guid tagId,
                ITagSubmissionRepository tagSubmissionRepo,
                ITagService tagService,
                CancellationToken ct) =>
            {
                var submission = await tagSubmissionRepo.GetByIdAsync(tagId, ct);
                if (submission is null)
                {
                    return Results.NotFound(new { error = "Tag submission not found." });
                }

                var result = await tagService.DenyTagAsync(submission.TargetId, tagId, ct);
                return Results.Ok(result);
            });

            // ── Dev Quick-Action — End a game ─────────────────────────────────

            devGames.MapPost("/end", async (
                Guid gameId,
                IGameRepository gameRepo,
                IGamePlayerRepository gamePlayerRepo,
                IGameService gameService,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var memberships = await gamePlayerRepo.GetByGameIdAsync(gameId, ct);
                var creator = memberships.FirstOrDefault(m => m.Role == GameRole.Creator);
                if (creator is null)
                {
                    return Results.NotFound(new { error = "Game creator not found." });
                }

                var result = await gameService.EndGameAsync(creator.PlayerId, gameId, ct);
                return Results.Ok(result);
            });

            // ── Dev Quick-Action — Seed synthetic feed entries ────────────────

            devGames.MapPost("/feed/seed", async (
                Guid gameId,
                DevSeedFeedRequest? request,
                IGameRepository gameRepo,
                IGamePlayerRepository gamePlayerRepo,
                IPlayerRepository playerRepo,
                IConditionLibrary conditionLibrary,
                IFeedService feedService,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var memberships = await gamePlayerRepo.GetByGameIdAsync(gameId, ct);
                var participants = new List<DevFeedParticipant>(memberships.Count);
                foreach (var membership in memberships)
                {
                    var player = await playerRepo.GetByIdAsync(membership.PlayerId, ct);
                    if (player is not null)
                    {
                        participants.Add(new DevFeedParticipant(player.Id, player.DisplayName));
                    }
                }

                var templates = await conditionLibrary.GetAsync(gameId, ct);
                var conditions = templates
                    .Select(condition => new ConditionText(
                        ConditionDescriptions.English(condition),
                        ConditionDescriptions.Dutch(condition)))
                    .ToList();
                var count = Math.Clamp(
                    request?.Count ?? FeedService.DefaultDevSeedCount,
                    1,
                    FeedService.MaximumDevSeedCount);

                var seededCount = await feedService.RecordDevEntriesAsync(
                    gameId,
                    game.CreatedAt,
                    participants,
                    conditions,
                    count,
                    ct);

                return Results.Ok(new { seededCount });
            });

            // ── Dev Quick-Action — Set a player's score ───────────────────────

            devGames.MapPost("/players/{playerId:guid}/score", async (
                Guid gameId,
                Guid playerId,
                DevSetScoreRequest request,
                IGameRepository gameRepo,
                IGamePlayerRepository gamePlayerRepo,
                IGameEventNotifier eventNotifier,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var membership = await gamePlayerRepo.GetAsync(gameId, playerId, ct);
                if (membership is null)
                {
                    return Results.NotFound(new { error = "Player is not in this game." });
                }

                membership.SetScore(request.Score);
                await gamePlayerRepo.UpdateAsync(membership, ct);
                await eventNotifier.ScoreUpdatedAsync(gameId.ToString(), ct);
                return Results.Ok(new { score = membership.Score });
            });

            // ── Dev Quick-Action — Set a game's scheduled end time ────────────

            devGames.MapPost("/scheduled-end", async (
                Guid gameId,
                DevSetScheduledEndRequest request,
                IGameRepository gameRepo,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                game.ForceScheduledEnd(request.EndsAt);
                await gameRepo.UpdateAsync(game, ct);
                return Results.NoContent();
            });

            // ── Dev Quick-Action — Set a game's start (creation) time ─────────

            devGames.MapPost("/created-at", async (
                Guid gameId,
                DevSetCreatedAtRequest request,
                IGameRepository gameRepo,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                if (double.IsNaN(request.HoursAgo) || double.IsInfinity(request.HoursAgo) || request.HoursAgo < 0)
                {
                    return Results.BadRequest(new { error = "Hours ago must be zero or greater." });
                }

                var createdAt = DateTimeOffset.UtcNow.AddHours(-request.HoursAgo);
                if (game.ScheduledEndAt is { } scheduledEndAt && createdAt > scheduledEndAt)
                {
                    return Results.BadRequest(new { error = "Game start must not be after the scheduled end time." });
                }

                game.ForceCreatedAt(createdAt);
                await gameRepo.UpdateAsync(game, ct);
                return Results.NoContent();
            });

            // ── Dev Quick-Action — Force the next assignment for a player ─────

            devGames.MapPost("/players/{playerId:guid}/force-assignment", async (
                Guid gameId,
                Guid playerId,
                IGameRepository gameRepo,
                IGamePlayerRepository gamePlayerRepo,
                IPlayerRepository playerRepo,
                IAssignmentRepository assignmentRepo,
                ITagSubmissionRepository tagSubmissionRepo,
                ITagService tagService,
                CancellationToken ct) =>
            {
                var game = await gameRepo.GetByIdAsync(gameId, ct);
                if (game is null)
                {
                    return Results.NotFound(new { error = "Game not found." });
                }

                var membership = await gamePlayerRepo.GetAsync(gameId, playerId, ct);
                if (membership is null)
                {
                    return Results.NotFound(new { error = "Player is not in this game." });
                }

                if (membership.GrudgeOffer is { } pendingOffer
                    && pendingOffer.ExpiresAt > DateTimeOffset.UtcNow)
                {
                    return Results.Ok(new DevForceAssignmentResultDto(
                        null,
                        await MapGrudgeOfferAsync(
                            pendingOffer, playerRepo, assignmentRepo, tagSubmissionRepo, gameId, playerId, ct)));
                }

                var assignment = await tagService.ForceAssignmentAsync(gameId, playerId, ct);
                if (assignment is not null)
                {
                    return Results.Ok(new DevForceAssignmentResultDto(assignment, null));
                }

                // The replacement path may have opened a grudge offer instead of assigning.
                var refreshed = await gamePlayerRepo.GetAsync(gameId, playerId, ct);
                if (refreshed?.GrudgeOffer is { } openedOffer
                    && openedOffer.ExpiresAt > DateTimeOffset.UtcNow)
                {
                    return Results.Ok(new DevForceAssignmentResultDto(
                        null,
                        await MapGrudgeOfferAsync(
                            openedOffer, playerRepo, assignmentRepo, tagSubmissionRepo, gameId, playerId, ct)));
                }

                return Results.BadRequest(new { error = "No assignment could be created." });
            });
        }

        app.MapHub<GameHub>("/hubs/game");
    }

    /// <summary>
    /// Backdates the hunter's assignment and the target's active assignment when they were made
    /// after the supplied submission time, so grudge and completion windows match the backdated tag.
    /// </summary>
    private static async Task BackdateAssignmentsForTagAsync(
        IAssignmentRepository assignmentRepository,
        Assignment hunterAssignment,
        Guid targetId,
        DateTimeOffset submittedAt,
        CancellationToken cancellationToken)
    {
        var earlier = submittedAt.AddMinutes(-1);
        if (hunterAssignment.AssignedAt > submittedAt)
        {
            hunterAssignment.SetAssignedAt(earlier);
            await assignmentRepository.UpdateAsync(hunterAssignment, cancellationToken);
        }

        var targetAssignment = await assignmentRepository.GetActiveByHunterIdAsync(
            hunterAssignment.GameId,
            targetId,
            cancellationToken);
        if (targetAssignment is not null && targetAssignment.AssignedAt > submittedAt)
        {
            targetAssignment.SetAssignedAt(earlier);
            await assignmentRepository.UpdateAsync(targetAssignment, cancellationToken);
        }
    }

    private static async Task<GrudgeOfferDto> MapGrudgeOfferAsync(
        GrudgeOffer offer,
        IPlayerRepository playerRepository,
        IAssignmentRepository assignmentRepository,
        ITagSubmissionRepository tagRepository,
        Guid gameId,
        Guid hunterId,
        CancellationToken cancellationToken)
    {
        var tags = await TagHistory.LoadAsync(assignmentRepository, tagRepository, gameId, cancellationToken);
        var candidates = new List<GrudgeCandidateDto>(offer.CandidatePlayerIds.Count);
        foreach (var candidateId in offer.CandidatePlayerIds)
        {
            var player = await playerRepository.GetByIdAsync(candidateId, cancellationToken);
            var lastTag = RevengeRules.FindMostRecentTagBy(tags, candidateId, hunterId);
            if (player is not null && lastTag is not null)
            {
                candidates.Add(new GrudgeCandidateDto(candidateId, player.DisplayName, lastTag.CompletedAt));
            }
        }

        return new GrudgeOfferDto(candidates, offer.OfferedAt, offer.ExpiresAt);
    }

    private static async Task<RevengeTargetRequest?> ReadOptionalRevengeTargetAsync(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (context.Request.ContentLength is null or 0)
        {
            return null;
        }

        return await context.Request.ReadFromJsonAsync<RevengeTargetRequest>(cancellationToken);
    }

    /// <summary>Requires the endpoint to be invoked with a valid bearer token.</summary>
    public static TBuilder RequirePlayer<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new RequirePlayerMetadata());
        return builder;
    }

    /// <summary>Gets the authenticated player identifier from the current request.</summary>
    public static Guid GetRequiredPlayerId(this HttpContext context)
    {
        if (context.Items[AuthenticationMiddleware.PlayerIdItemKey] is Guid playerId)
        {
            return playerId;
        }

        throw new UnauthorizedException("Authentication is required for this operation.");
    }

    /// <summary>Gets the authenticated player DTO from the current request.</summary>
    public static PlayerDto GetAuthenticatedPlayer(this HttpContext context)
    {
        if (context.Items[AuthenticationMiddleware.PlayerItemKey] is PlayerDto player)
        {
            return player;
        }

        throw new UnauthorizedException("Authentication is required for this operation.");
    }
}
