using HakwadagAssassinGame.Core.Enums;
using System.Text.Json.Serialization;

namespace HakwadagAssassinGame.Core.Entities;

/// <summary>Represents a player's membership and score in a game.</summary>
public sealed class GamePlayer
{
    [JsonConstructor]
    public GamePlayer(
        Guid gameId,
        Guid playerId,
        GameRole role,
        int score = 0,
        bool isActive = true,
        bool isParticipating = true,
        int rerollsUsed = 0,
        List<BadgeAward>? badges = null,
        DateTimeOffset? behindNotifiedAt = null,
        GrudgeOffer? grudgeOffer = null,
        DateTimeOffset? lastAbandonedAt = null,
        bool isHidden = false)
    {
        if (gameId == Guid.Empty)
        {
            throw new ArgumentException("A game identifier is required.", nameof(gameId));
        }

        if (playerId == Guid.Empty)
        {
            throw new ArgumentException("A player identifier is required.", nameof(playerId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(rerollsUsed);

        GameId = gameId;
        PlayerId = playerId;
        Role = role;
        Score = score;
        IsActive = isActive;
        IsParticipating = isParticipating;
        RerollsUsed = rerollsUsed;
        Badges = badges?.ToList() ?? [];
        BehindNotifiedAt = behindNotifiedAt;
        GrudgeOffer = grudgeOffer;
        LastAbandonedAt = lastAbandonedAt;
        IsHidden = isHidden;
    }

    /// <summary>Creates a game membership.</summary>
    public static GamePlayer Create(
        Guid gameId,
        Guid playerId,
        GameRole role = GameRole.Player,
        int rerollsUsed = 0) =>
        new(gameId, playerId, role, rerollsUsed: rerollsUsed);

    /// <summary>Gets the game identifier.</summary>
    public Guid GameId { get; private set; }

    /// <summary>Gets the player identifier.</summary>
    public Guid PlayerId { get; private set; }

    /// <summary>Gets the player's role in the game.</summary>
    public GameRole Role { get; private set; }

    /// <summary>Gets the player's score.</summary>
    public int Score { get; private set; }

    /// <summary>Gets the number of condition rerolls the player has used in this game.</summary>
    public int RerollsUsed { get; private set; }

    /// <summary>Gets a value indicating whether the player is still active in the game.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Gets a value indicating whether the player is participating in the game.</summary>
    public bool IsParticipating { get; private set; }

    /// <summary>Gets the badges the player earned, in the order they were awarded.</summary>
    public List<BadgeAward> Badges { get; private set; }

    /// <summary>Gets when the player was last notified about being behind, or null when the player is not in a behind episode.</summary>
    public DateTimeOffset? BehindNotifiedAt { get; private set; }

    /// <summary>Gets the player's pending revenge offer, or null when none is open.</summary>
    public GrudgeOffer? GrudgeOffer { get; private set; }

    /// <summary>Gets when the player most recently abandoned an assignment, or null when they never have.</summary>
    public DateTimeOffset? LastAbandonedAt { get; private set; }

    /// <summary>Gets whether the player has hidden this game from their active game list.</summary>
    public bool IsHidden { get; private set; }

    /// <summary>Awards badges to the player.</summary>
    public void AwardBadges(IEnumerable<BadgeType> types, DateTimeOffset awardedAt, Guid? relatedPlayerId = null)
    {
        ArgumentNullException.ThrowIfNull(types);
        Badges.AddRange(types.Distinct().Select(type => new BadgeAward(type, awardedAt, relatedPlayerId)));
    }

    /// <summary>Marks the player as notified for the current behind episode.</summary>
    public void MarkBehindNotified(DateTimeOffset notifiedAt) => BehindNotifiedAt = notifiedAt;

    /// <summary>Ends the player's behind episode, so a later episode notifies again.</summary>
    public void ClearBehindNotified() => BehindNotifiedAt = null;

    /// <summary>Opens a revenge offer for the player.</summary>
    public void SetGrudgeOffer(GrudgeOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        GrudgeOffer = offer;
    }

    /// <summary>Closes the player's revenge offer.</summary>
    public void ClearGrudgeOffer() => GrudgeOffer = null;

    /// <summary>Records that the player abandoned their assignment at the given time, anchoring a fresh cooldown.</summary>
    public void MarkAbandoned(DateTimeOffset abandonedAt) => LastAbandonedAt = abandonedAt;

    /// <summary>Hides this game from the player's active game list.</summary>
    public void Hide() => IsHidden = true;

    /// <summary>Restores this game to the player's active game list.</summary>
    public void Unhide() => IsHidden = false;

    /// <summary>Sets whether the player is participating in the game.</summary>
    public void SetParticipating(bool isParticipating) => IsParticipating = isParticipating;

    /// <summary>Resets the player's score to zero.</summary>
    public void ResetScore() => Score = 0;

    /// <summary>Sets the player's score directly.</summary>
    public void SetScore(int score)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(score);
        Score = score;
    }

    /// <summary>Adds points to the player's score.</summary>
    public void AddScore(int points)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);
        Score += points;
    }

    /// <summary>Removes points from the player's score.</summary>
    public void RemoveScore(int points)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);
        if (points > Score)
        {
            throw new InvalidOperationException("A score cannot become negative.");
        }

        Score -= points;
    }

    /// <summary>Consumes one condition reroll if the player has any remaining.</summary>
    public void UseReroll(int maxRerolls)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRerolls);
        if (RerollsUsed >= maxRerolls)
        {
            throw new InvalidOperationException("No rerolls remaining.");
        }

        RerollsUsed++;
    }

    /// <summary>Marks the player as no longer active in the game.</summary>
    public void Deactivate() => IsActive = false;

    /// <summary>Promotes a regular player to co-admin.</summary>
    public void PromoteToCoAdmin()
    {
        if (Role == GameRole.Creator)
        {
            throw new InvalidOperationException("The creator cannot be changed to co-admin.");
        }

        Role = GameRole.CoAdmin;
    }

    /// <summary>Demotes a co-admin to a regular player.</summary>
    public void DemoteToPlayer()
    {
        if (Role == GameRole.Creator)
        {
            throw new InvalidOperationException("The creator cannot be demoted.");
        }

        Role = GameRole.Player;
    }
}
