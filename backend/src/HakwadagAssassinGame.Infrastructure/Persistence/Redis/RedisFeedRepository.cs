using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Infrastructure.Persistence.Json;
using StackExchange.Redis;

namespace HakwadagAssassinGame.Infrastructure.Persistence.Redis;

/// <summary>Stores the newest activity-feed stories for each game in a capped Redis list.</summary>
public sealed class RedisFeedRepository : RedisRepositoryBase, IFeedRepository
{
    // Large but finite: at ~200 bytes per entry even 1,000 entries are trivially
    // small, while big multi-day games can realistically produce several hundred
    // stories. Entries only need to outlive the game itself.
    private const int MaximumEntriesPerGame = 1_000;

    /// <summary>Initializes a Redis feed repository.</summary>
    public RedisFeedRepository(IConnectionMultiplexer connectionMultiplexer)
        : base(connectionMultiplexer)
    {
    }

    /// <inheritdoc />
    public async Task AppendAsync(FeedEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Text);
        cancellationToken.ThrowIfCancellationRequested();

        var key = FeedKey(entry.GameId);
        var json = RedisJsonSerializer.Serialize(entry, GameJsonContext.Default.FeedEntry);
        await Database.ListLeftPushAsync(key, json).WaitAsync(cancellationToken);
        await Database.ListTrimAsync(key, 0, MaximumEntriesPerGame - 1).WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedEntry>> GetPageAsync(
        Guid gameId,
        string? beforeId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        cancellationToken.ThrowIfCancellationRequested();

        var values = await Database.ListRangeAsync(FeedKey(gameId), 0, -1).WaitAsync(cancellationToken);
        var entries = values
            .Select(value => RedisJsonSerializer.Deserialize(
                value.ToString(),
                GameJsonContext.Default.FeedEntry))
            .Where(entry => entry is not null)
            .Select(entry => entry!)
            .Where(entry => string.IsNullOrWhiteSpace(beforeId)
                || string.CompareOrdinal(entry.Id, beforeId) < 0)
            .OrderByDescending(entry => entry.Id, StringComparer.Ordinal)
            .Take(limit)
            .ToArray();

        return entries;
    }

    private static string FeedKey(Guid gameId) => $"feed:{gameId}";
}
