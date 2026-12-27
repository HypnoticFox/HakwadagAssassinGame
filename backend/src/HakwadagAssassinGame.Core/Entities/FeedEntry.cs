using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Core.Entities;

/// <summary>A finished, immutable story recorded in a game's activity feed.</summary>
public sealed record FeedEntry(
    string Id,
    Guid GameId,
    FeedEventType Type,
    string Text,
    DateTimeOffset CreatedAt,
    Guid? ActorPlayerId,
    Guid? TargetPlayerId);
