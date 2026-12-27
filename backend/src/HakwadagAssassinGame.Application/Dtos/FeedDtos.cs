using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Describes a finished story in a game's activity feed.</summary>
public sealed record FeedEntryDto(
    string Id,
    FeedEventType Type,
    string Text,
    DateTimeOffset CreatedAt,
    Guid? ActorPlayerId,
    Guid? TargetPlayerId);

/// <summary>A page of activity-feed stories.</summary>
public sealed record FeedPageDto(IReadOnlyList<FeedEntryDto> Entries, bool HasMore);
