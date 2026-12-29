using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Request for the development-only auth bypass endpoint.</summary>
/// <param name="Email">Optional email address; a random dev address is used when omitted.</param>
public record DevLoginRequest(string? Email);

/// <summary>Request for the development-only seed-game endpoint.</summary>
/// <param name="PlayerCount">Number of players to seed (default 5, min 3, max 20).</param>
/// <param name="AutoStart">Whether to automatically start the game after seeding (default true).</param>
public record SeedGameRequest(int? PlayerCount, bool? AutoStart);

/// <summary>A seeded player with their authentication token.</summary>
/// <param name="Player">The player details.</param>
/// <param name="Token">The authentication token.</param>
/// <param name="Role">The player's role in the seeded game.</param>
public record SeededPlayerDto(PlayerDto Player, string Token, GameRole Role);

/// <summary>Response returned after seeding a game for testing.</summary>
/// <param name="Game">The created game.</param>
/// <param name="Players">The seeded players with their tokens.</param>
public record SeedGameResponse(GameDto Game, List<SeededPlayerDto> Players);

/// <summary>A player available to synthetic development feed entries.</summary>
/// <param name="PlayerId">The player identifier, or null for a generic placeholder.</param>
/// <param name="DisplayName">The display name used in the generated story.</param>
public record DevFeedParticipant(Guid? PlayerId, string DisplayName);

/// <summary>A condition phrase in both supported languages for synthetic feed entries.</summary>
/// <param name="English">The English condition text.</param>
/// <param name="Dutch">The Dutch condition text.</param>
public record ConditionText(string English, string Dutch);
