using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Represents a player's position on the leaderboard.</summary>
/// <param name="Badges">The badge types the player earned, most recently earned first.</param>
public record LeaderboardEntryDto(PlayerDto Player, int Score, int Tags, IReadOnlyList<BadgeType> Badges);
