using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>Provides assignment queries.</summary>
public interface IAssignmentService
{
    /// <summary>Gets the active assignment for a player in a game.</summary>
    Task<AssignmentDto> GetMyAssignmentAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Gets the time when a player can receive their next assignment in a game, and any pending revenge offer.</summary>
    Task<NextAssignmentAvailabilityDto> GetNextAvailabilityAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default);
}

/// <summary>Default assignment query service.</summary>
public sealed class AssignmentService : IAssignmentService
{
    private readonly IAssignmentRepository assignmentRepository;
    private readonly IPlayerRepository playerRepository;
    private readonly IGamePlayerRepository gamePlayerRepository;
    private readonly IGameRepository gameRepository;
    private readonly ITagSubmissionRepository tagRepository;

    /// <summary>Initializes the assignment service.</summary>
    public AssignmentService(
        IAssignmentRepository assignmentRepository,
        IPlayerRepository playerRepository,
        IGamePlayerRepository gamePlayerRepository,
        IGameRepository gameRepository,
        ITagSubmissionRepository tagRepository)
    {
        this.assignmentRepository = assignmentRepository;
        this.playerRepository = playerRepository;
        this.gamePlayerRepository = gamePlayerRepository;
        this.gameRepository = gameRepository;
        this.tagRepository = tagRepository;
    }

    /// <inheritdoc />
    public async Task<AssignmentDto> GetMyAssignmentAsync(Guid playerId, Guid gameId, CancellationToken cancellationToken = default)
    {
        var membership = await ServiceHelpers.RequireMembershipAsync(gamePlayerRepository, gameId, playerId, cancellationToken);
        var assignment = await assignmentRepository.GetActiveByHunterIdAsync(gameId, playerId, cancellationToken)
            ?? throw new AssignmentNotFoundException(playerId);
        if (assignment.Status != AssignmentStatus.Active)
        {
            throw new AssignmentNotFoundException(assignment.Id);
        }

        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);
        var memberships = await gamePlayerRepository.GetByGameIdAsync(gameId, cancellationToken);
        var players = new List<Core.Entities.Player>();
        foreach (var activeMembership in memberships.Where(item => item.IsActive))
        {
            players.Add(await ServiceHelpers.RequirePlayerAsync(
                playerRepository,
                activeMembership.PlayerId,
                cancellationToken));
        }

        var target = await ServiceHelpers.RequirePlayerAsync(playerRepository, assignment.TargetId, cancellationToken);

        // A behind hunter with a normal assignment may switch it to revenge on any outstanding tagger.
        Core.Entities.Player? revengeTarget = null;
        List<RevengeCandidateDto>? revengeCandidates = null;
        if (!assignment.IsRevenge
            && membership.GrudgeOffer is null
            && RevengeRules.IsBehind(game, memberships, playerId))
        {
            var grudges = RevengeRules.FindOutstandingGrudges(
                await TagHistory.LoadAsync(assignmentRepository, tagRepository, gameId, cancellationToken),
                memberships,
                playerId);
            if (grudges.Count > 0)
            {
                revengeCandidates = new List<RevengeCandidateDto>(grudges.Count);
                foreach (var grudge in grudges)
                {
                    var candidate = players.FirstOrDefault(player => player.Id == grudge.TaggerId);
                    if (candidate is not null)
                    {
                        revengeCandidates.Add(new RevengeCandidateDto(
                            grudge.TaggerId,
                            candidate.DisplayName,
                            candidate.AvatarUrl,
                            grudge.LastTaggedAt));
                    }
                }

                revengeTarget = players.FirstOrDefault(player => player.Id == grudges[0].TaggerId);
            }
        }

        // Switching to revenge is a passive comeback mechanism: it is only available once the game
        // has been running for at least the comeback window. The candidates are still computed so the
        // frontend can show them the moment the game crosses the age threshold.
        var canSwitchToRevenge = revengeTarget is not null
            && RevengeRules.IsComebackWindowElapsed(game, DateTimeOffset.UtcNow);

        return ServiceHelpers.MapAssignment(
            assignment,
            target,
            players,
            Math.Max(0, game.MaxRerollsPerPlayer - membership.RerollsUsed),
            revengeTarget,
            revengeCandidates,
            canSwitchToRevenge);
    }

    /// <inheritdoc />
    public async Task<NextAssignmentAvailabilityDto> GetNextAvailabilityAsync(
        Guid playerId,
        Guid gameId,
        CancellationToken cancellationToken = default)
    {
        var membership = await ServiceHelpers.RequireMembershipAsync(gamePlayerRepository, gameId, playerId, cancellationToken);
        var game = await ServiceHelpers.RequireGameAsync(gameRepository, gameId, cancellationToken);

        if (await assignmentRepository.GetActiveByHunterIdAsync(gameId, playerId, cancellationToken) is not null)
        {
            // The player already has an active assignment.
            return new NextAssignmentAvailabilityDto(null);
        }

        if (membership.GrudgeOffer is { } offer && offer.ExpiresAt > DateTimeOffset.UtcNow)
        {
            // The player is deciding on revenge; a normal assignment follows when the offer expires.
            return new NextAssignmentAvailabilityDto(
                offer.ExpiresAt,
                new GrudgeOfferDto(
                    await BuildGrudgeOfferCandidatesAsync(offer, gameId, playerId, cancellationToken),
                    offer.OfferedAt,
                    offer.ExpiresAt));
        }

        var latest = await assignmentRepository.GetMostRecentByHunterIdAsync(gameId, playerId, cancellationToken);
        if (game.AssignmentCooldownMinutes <= 0)
        {
            // No cooldown configured — available right away.
            return new NextAssignmentAvailabilityDto(DateTimeOffset.UtcNow);
        }

        var availableAt = ServiceHelpers.CooldownAnchor(latest, membership)
            + TimeSpan.FromMinutes(game.AssignmentCooldownMinutes);
        return new NextAssignmentAvailabilityDto(
            availableAt > DateTimeOffset.UtcNow ? availableAt : DateTimeOffset.UtcNow);
    }

    private async Task<List<GrudgeCandidateDto>> BuildGrudgeOfferCandidatesAsync(
        GrudgeOffer offer,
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

        return candidates;
    }
}
