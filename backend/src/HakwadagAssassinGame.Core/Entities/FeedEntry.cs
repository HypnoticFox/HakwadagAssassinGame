using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Core.Entities;

/// <summary>A finished, immutable story recorded in a game's activity feed.</summary>
/// <remarks>
/// <see cref="Text"/> is the English rendering and <see cref="TextNl"/> the Dutch one.
/// New entries always store both; <see cref="TextNl"/> is null only for entries
/// persisted before the Dutch translations existed.
/// </remarks>
public sealed record FeedEntry(
    string Id,
    Guid GameId,
    FeedEventType Type,
    string Text,
    DateTimeOffset CreatedAt,
    Guid? ActorPlayerId,
    Guid? TargetPlayerId,
    string? TextNl = null);
