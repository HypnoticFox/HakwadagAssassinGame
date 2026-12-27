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
        int rerollsUsed = 0)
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

    /// <summary>Sets whether the player is participating in the game.</summary>
    public void SetParticipating(bool isParticipating) => IsParticipating = isParticipating;

    /// <summary>Resets the player's score to zero.</summary>
    public void ResetScore() => Score = 0;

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
