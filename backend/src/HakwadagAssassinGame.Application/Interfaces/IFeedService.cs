using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Core.Enums;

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
        string conditionEnglish,
        string conditionDutch,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset? occurredAt = null,
        CancellationToken cancellationToken = default);

    /// <summary>Records a denied attempt without identifying the hunter.</summary>
    Task RecordTagDeniedAsync(
        Guid gameId,
        Guid targetPlayerId,
        string targetName,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset? occurredAt = null,
        CancellationToken cancellationToken = default);

    /// <summary>Records a change in the game's leading player.</summary>
    Task RecordLeadChangeAsync(
        Guid gameId,
        Guid newLeaderPlayerId,
        string newLeaderName,
        Guid? oldLeaderPlayerId,
        string? oldLeaderName,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset? occurredAt = null,
        CancellationToken cancellationToken = default);

    /// <summary>Records a badge a hunter earned, with the tagged player when the badge involves one.</summary>
    Task RecordBadgeAwardedAsync(
        Guid gameId,
        BadgeType badge,
        Guid hunterPlayerId,
        string hunterName,
        Guid? targetPlayerId,
        string? targetName,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset? occurredAt = null,
        CancellationToken cancellationToken = default);

    /// <summary>Gets a newest-first feed page.</summary>
    Task<FeedPageDto> GetPageAsync(
        Guid gameId,
        string? beforeId,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Appends synthetic stories for development and testing.</summary>
    Task<int> RecordDevEntriesAsync(
        Guid gameId,
        DateTimeOffset gameCreatedAt,
        IReadOnlyList<DevFeedParticipant> participants,
        IReadOnlyList<ConditionText> conditions,
        int count,
        CancellationToken cancellationToken = default);
}
