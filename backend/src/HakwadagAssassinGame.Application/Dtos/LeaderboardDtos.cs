using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>A badge the player earned, with the number of times they earned it.</summary>
/// <param name="Type">The badge type.</param>
/// <param name="Count">The number of times the player earned this badge.</param>
public record BadgeCountDto(BadgeType Type, int Count);

/// <summary>Represents a player's position on the leaderboard.</summary>
/// <param name="Badges">The badges the player earned with their counts, most recently earned first.</param>
public record LeaderboardEntryDto(PlayerDto Player, int Score, int Tags, IReadOnlyList<BadgeCountDto> Badges);
