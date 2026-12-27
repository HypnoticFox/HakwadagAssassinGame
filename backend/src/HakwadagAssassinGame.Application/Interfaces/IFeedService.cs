using HakwadagAssassinGame.Application.Dtos;

namespace HakwadagAssassinGame.Application.Interfaces;

/// <summary>Records and queries finished game-feed stories.</summary>
public interface IFeedService
{
    /// <summary>Records a confirmed tag with both players identified.</summary>
    Task RecordTagConfirmedAsync(
        Guid gameId,
        Guid hunterPlayerId,
        string hunterName,
        Guid targetPlayerId,
        string targetName,
        string condition,
        DateTimeOffset gameCreatedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Records a denied attempt without identifying the hunter.</summary>
    Task RecordTagDeniedAsync(
        Guid gameId,
        Guid targetPlayerId,
        string targetName,
        DateTimeOffset gameCreatedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Records a change in the game's leading player.</summary>
    Task RecordLeadChangeAsync(
        Guid gameId,
        Guid newLeaderPlayerId,
        string newLeaderName,
        Guid? oldLeaderPlayerId,
        string? oldLeaderName,
        DateTimeOffset gameCreatedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Gets a newest-first feed page.</summary>
    Task<FeedPageDto> GetPageAsync(
        Guid gameId,
        string? beforeId,
        int limit,
        CancellationToken cancellationToken = default);
}
