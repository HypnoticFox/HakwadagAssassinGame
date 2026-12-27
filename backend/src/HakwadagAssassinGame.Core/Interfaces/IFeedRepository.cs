using HakwadagAssassinGame.Core.Entities;

namespace HakwadagAssassinGame.Core.Interfaces;

/// <summary>Stores and pages a game's activity feed.</summary>
public interface IFeedRepository
{
    /// <summary>Adds a feed entry, retaining only the newest entries for its game.</summary>
    Task AppendAsync(FeedEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Gets a newest-first page, containing entries before the optional cursor.</summary>
    Task<IReadOnlyList<FeedEntry>> GetPageAsync(
        Guid gameId,
        string? beforeId,
        int limit,
        CancellationToken cancellationToken = default);
}
