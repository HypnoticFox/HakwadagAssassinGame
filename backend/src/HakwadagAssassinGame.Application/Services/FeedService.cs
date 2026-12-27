using System.Globalization;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>Creates, persists, and broadcasts game-feed stories.</summary>
public sealed class FeedService : IFeedService
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;

    private readonly IFeedRepository feedRepository;
    private readonly IGameEventNotifier gameEventNotifier;
    private readonly ILogger<FeedService> logger;

    /// <summary>Initializes the feed service.</summary>
    public FeedService(
        IFeedRepository feedRepository,
        IGameEventNotifier gameEventNotifier,
        ILogger<FeedService> logger)
    {
        this.feedRepository = feedRepository;
        this.gameEventNotifier = gameEventNotifier;
        this.logger = logger;
    }

    /// <inheritdoc />
    public Task RecordTagConfirmedAsync(
        Guid gameId,
        Guid hunterPlayerId,
        string hunterName,
        Guid targetPlayerId,
        string targetName,
        string condition,
        DateTimeOffset gameCreatedAt,
        CancellationToken cancellationToken = default)
    {
        var createdAt = DateTimeOffset.UtcNow;
        var entry = new FeedEntry(
            CreateId(createdAt),
            gameId,
            FeedEventType.TagConfirmed,
            FeedStories.CreateTagConfirmed(hunterName, targetName, condition, gameCreatedAt, createdAt),
            createdAt,
            hunterPlayerId,
            targetPlayerId);

        return AppendAndNotifySafelyAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public Task RecordTagDeniedAsync(
        Guid gameId,
        Guid targetPlayerId,
        string targetName,
        DateTimeOffset gameCreatedAt,
        CancellationToken cancellationToken = default)
    {
        var createdAt = DateTimeOffset.UtcNow;
        var entry = new FeedEntry(
            CreateId(createdAt),
            gameId,
            FeedEventType.TagDenied,
            FeedStories.CreateTagDenied(targetName, gameCreatedAt, createdAt),
            createdAt,
            null,
            targetPlayerId);

        return AppendAndNotifySafelyAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public Task RecordLeadChangeAsync(
        Guid gameId,
        Guid newLeaderPlayerId,
        string newLeaderName,
        Guid? oldLeaderPlayerId,
        string? oldLeaderName,
        DateTimeOffset gameCreatedAt,
        CancellationToken cancellationToken = default)
    {
        var createdAt = DateTimeOffset.UtcNow;
        var entry = new FeedEntry(
            CreateId(createdAt),
            gameId,
            FeedEventType.LeadChange,
            FeedStories.CreateLeadChange(newLeaderName, oldLeaderName, gameCreatedAt, createdAt),
            createdAt,
            newLeaderPlayerId,
            oldLeaderPlayerId);

        return AppendAndNotifySafelyAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FeedPageDto> GetPageAsync(
        Guid gameId,
        string? beforeId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaximumPageSize);

        var entries = await feedRepository.GetPageAsync(
            gameId,
            beforeId,
            limit + 1,
            cancellationToken);
        var hasMore = entries.Count > limit;
        var page = entries
            .Take(limit)
            .Select(ToDto)
            .ToArray();

        return new FeedPageDto(page, hasMore);
    }

    private async Task AppendAndNotifySafelyAsync(FeedEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            await feedRepository.AppendAsync(entry, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Appending feed entry {FeedEntryId} for game {GameId} failed.",
                entry.Id,
                entry.GameId);
            return;
        }

        try
        {
            await gameEventNotifier.FeedUpdatedAsync(
                entry.GameId.ToString(),
                ToDto(entry),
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
                "Broadcasting feed entry {FeedEntryId} for game {GameId} failed.",
                entry.Id,
                entry.GameId);
        }
    }

    private static FeedEntryDto ToDto(FeedEntry entry) =>
        new(
            entry.Id,
            entry.Type,
            entry.Text,
            entry.CreatedAt,
            entry.ActorPlayerId,
            entry.TargetPlayerId);

    private static string CreateId(DateTimeOffset createdAt)
    {
        var ticks = createdAt.UtcDateTime.Ticks.ToString("D19", CultureInfo.InvariantCulture);
        var suffix = Guid.NewGuid().ToString("N")[..12];
        return $"{ticks}-{suffix}";
    }
}
