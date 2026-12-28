using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Core.Entities;

/// <summary>A badge a player earned, with the player it was earned against when applicable.</summary>
public sealed record BadgeAward(BadgeType Type, DateTimeOffset AwardedAt, Guid? RelatedPlayerId);
