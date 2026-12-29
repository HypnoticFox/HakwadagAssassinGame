using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Describes a finished story in a game's activity feed.</summary>
/// <remarks><see cref="TextNl"/> is null for entries stored before Dutch translations existed.</remarks>
public sealed record FeedEntryDto(
    string Id,
    FeedEventType Type,
    string Text,
    string? TextNl,
    DateTimeOffset CreatedAt,
    Guid? ActorPlayerId,
    Guid? TargetPlayerId);

/// <summary>A page of activity-feed stories.</summary>
public sealed record FeedPageDto(IReadOnlyList<FeedEntryDto> Entries, bool HasMore);
