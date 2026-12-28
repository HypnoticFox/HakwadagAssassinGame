namespace HakwadagAssassinGame.Core.Entities;

/// <summary>
/// A pending invitation for a player to take revenge on the player who most recently tagged them.
/// The player claims it (revenge or normal assignment) before <see cref="ExpiresAt"/>; afterwards
/// a normal assignment is created instead.
/// </summary>
public sealed record GrudgeOffer(Guid TaggerPlayerId, DateTimeOffset OfferedAt, DateTimeOffset ExpiresAt);
