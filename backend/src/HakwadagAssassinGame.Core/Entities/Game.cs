using HakwadagAssassinGame.Core.Enums;
using System.Text.Json.Serialization;

namespace HakwadagAssassinGame.Core.Entities;

/// <summary>Represents a temporary Hakwadag game.</summary>
public sealed class Game
{
    [JsonConstructor]
    public Game(
        Guid id,
        string name,
        string inviteCode,
        GameStatus status,
        DateTimeOffset createdAt,
        DateTimeOffset? scheduledEndAt,
        DateTimeOffset? endedAt,
        int maxPlayers,
        int basePointsPerTag,
        Dictionary<ConditionType, int> conditionBonuses,
        TimeSpan confirmationTimeout,
        int assignmentCooldownMinutes,
        List<SafeTimeBlock> safeTimeBlocks,
        int maxRerollsPerPlayer = 2,
        int comebackThresholdTags = 3,
        int comebackBonusPoints = 50,
        int comebackWindowHours = 12,
        int revengeBonusPoints = 50,
        int grudgeOfferExpiryHours = 24,
        int finalStretchHours = 2)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(inviteCode);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPlayers, 3);
        ArgumentOutOfRangeException.ThrowIfNegative(basePointsPerTag);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(confirmationTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(assignmentCooldownMinutes);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRerollsPerPlayer);
        ArgumentOutOfRangeException.ThrowIfLessThan(comebackThresholdTags, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(comebackBonusPoints);
        ArgumentOutOfRangeException.ThrowIfLessThan(comebackWindowHours, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(revengeBonusPoints);
        ArgumentOutOfRangeException.ThrowIfLessThan(grudgeOfferExpiryHours, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(finalStretchHours, 1);

        Id = id;
        Name = name;
        InviteCode = inviteCode;
        Status = status;
        CreatedAt = createdAt;
        ScheduledEndAt = scheduledEndAt;
        EndedAt = endedAt;
        MaxPlayers = maxPlayers;
        BasePointsPerTag = basePointsPerTag;
        ConditionBonuses = conditionBonuses is null
            ? new Dictionary<ConditionType, int>()
            : new Dictionary<ConditionType, int>(conditionBonuses);
        if (ConditionBonuses.Values.Any(static bonus => bonus < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(conditionBonuses), "Condition bonuses cannot be negative.");
        }

        ConfirmationTimeout = confirmationTimeout;
        AssignmentCooldownMinutes = assignmentCooldownMinutes;
        SafeTimeBlocks = safeTimeBlocks?.ToList() ?? [];
        MaxRerollsPerPlayer = maxRerollsPerPlayer;
        ComebackThresholdTags = comebackThresholdTags;
        ComebackBonusPoints = comebackBonusPoints;
        ComebackWindowHours = comebackWindowHours;
        RevengeBonusPoints = revengeBonusPoints;
        GrudgeOfferExpiryHours = grudgeOfferExpiryHours;
        FinalStretchHours = finalStretchHours;
    }

    /// <summary>Creates a game in the not-started state.</summary>
    public static Game Create(
        string name,
        string inviteCode,
        DateTimeOffset? scheduledEndAt,
        int maxPlayers,
        int basePointsPerTag,
        IDictionary<ConditionType, int>? conditionBonuses = null,
        TimeSpan? confirmationTimeout = null,
        IEnumerable<SafeTimeBlock>? safeTimeBlocks = null,
        Guid? id = null,
        DateTimeOffset? createdAt = null,
        int? assignmentCooldownMinutes = null,
        int maxRerollsPerPlayer = 2,
        int comebackThresholdTags = 3,
        int comebackBonusPoints = 50,
        int comebackWindowHours = 12,
        int revengeBonusPoints = 50,
        int grudgeOfferExpiryHours = 24,
        int finalStretchHours = 2) => new(
            id ?? Guid.NewGuid(),
            name,
            inviteCode,
            GameStatus.NotStarted,
            createdAt ?? DateTimeOffset.UtcNow,
            scheduledEndAt,
            null,
            maxPlayers,
            basePointsPerTag,
            conditionBonuses is null ? new Dictionary<ConditionType, int>() : new Dictionary<ConditionType, int>(conditionBonuses),
            confirmationTimeout ?? TimeSpan.FromMinutes(5),
            assignmentCooldownMinutes ?? 30,
            safeTimeBlocks?.ToList() ?? [],
            maxRerollsPerPlayer,
            comebackThresholdTags,
            comebackBonusPoints,
            comebackWindowHours,
            revengeBonusPoints,
            grudgeOfferExpiryHours,
            finalStretchHours);

    /// <summary>Gets the game identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the display name of the game.</summary>
    public string Name { get; private set; }

    /// <summary>Gets the code players use to join the game.</summary>
    public string InviteCode { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public GameStatus Status { get; private set; }

    /// <summary>Gets the time at which the game was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the scheduled end time, or null when the game has no fixed end time.</summary>
    public DateTimeOffset? ScheduledEndAt { get; private set; }

    /// <summary>Gets the actual end time, or null while the game is running.</summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Gets the maximum number of players.</summary>
    public int MaxPlayers { get; private set; }

    /// <summary>Gets the base score awarded for a confirmed tag.</summary>
    public int BasePointsPerTag { get; private set; }

    /// <summary>Gets the score bonus for each condition type.</summary>
    public Dictionary<ConditionType, int> ConditionBonuses { get; private set; }

    /// <summary>Gets the time before an unresolved tag is automatically confirmed.</summary>
    public TimeSpan ConfirmationTimeout { get; private set; }

    /// <summary>Gets the minimum number of minutes a player must wait between assignments. Zero disables the cooldown.</summary>
    public int AssignmentCooldownMinutes { get; private set; }

    /// <summary>Gets the maximum number of condition rerolls each player can use in this game.</summary>
    public int MaxRerollsPerPlayer { get; private set; }

    /// <summary>Gets the periods during which tags are not allowed.</summary>
    public List<SafeTimeBlock> SafeTimeBlocks { get; private set; }

    /// <summary>Gets how many tags (in base points) behind the leader a player must be to count as behind.</summary>
    public int ComebackThresholdTags { get; private set; }

    /// <summary>Gets the bonus points for a tag completed by a player who is behind and has not tagged recently.</summary>
    public int ComebackBonusPoints { get; private set; }

    /// <summary>Gets how many hours without a completed tag qualify a behind player for the comeback bonus.</summary>
    public int ComebackWindowHours { get; private set; }

    /// <summary>Gets the bonus points for a completed revenge tag by a player who is behind.</summary>
    public int RevengeBonusPoints { get; private set; }

    /// <summary>Gets how many hours a revenge offer stays open before a normal assignment is created instead.</summary>
    public int GrudgeOfferExpiryHours { get; private set; }

    /// <summary>Gets the length, in hours, of the final stretch before the scheduled end time.</summary>
    public int FinalStretchHours { get; private set; }

    /// <summary>Starts the game.</summary>
    public void Start()
    {
        if (Status != GameStatus.NotStarted)
        {
            throw new InvalidOperationException("Only a game that has not started can be started.");
        }

        Status = GameStatus.Active;
    }

    /// <summary>Sets the scheduled end time. Only valid before the game starts.</summary>
    public void SetScheduledEnd(DateTimeOffset? scheduledEndAt)
    {
        if (Status != GameStatus.NotStarted)
        {
            throw new InvalidOperationException("The scheduled end time can only be changed before the game starts.");
        }
        ScheduledEndAt = scheduledEndAt;
    }

    /// <summary>Extends the scheduled end time by the given duration. Only valid while the game is active.</summary>
    public void ExtendTime(TimeSpan extension)
    {
        if (Status != GameStatus.Active)
        {
            throw new InvalidOperationException("Time can only be extended while the game is active.");
        }
        if (extension <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(extension), "Extension must be positive.");
        }
        ScheduledEndAt = (ScheduledEndAt ?? DateTimeOffset.UtcNow) + extension;
    }

    /// <summary>
    /// Sets the scheduled end time regardless of the game's lifecycle state.
    /// Intended for development tooling only; production code should use
    /// <see cref="SetScheduledEnd"/> before the game starts or <see cref="ExtendTime"/> while it is active.
    /// </summary>
    public void ForceScheduledEnd(DateTimeOffset? scheduledEndAt) => ScheduledEndAt = scheduledEndAt;

    /// <summary>
    /// Sets the creation time regardless of the game's lifecycle state.
    /// Intended for development tooling only; production code should not alter when a game was created.
    /// </summary>
    public void ForceCreatedAt(DateTimeOffset createdAt) => CreatedAt = createdAt;

    /// <summary>Ends the game at the supplied time.</summary>
    public void End(DateTimeOffset? endedAt = null)
    {
        if (Status == GameStatus.Ended)
        {
            return;
        }

        Status = GameStatus.Ended;
        EndedAt = endedAt ?? DateTimeOffset.UtcNow;
    }

    /// <summary>Updates the confirmation timeout. Only valid while the game is active.</summary>
    public void UpdateConfirmationTimeout(TimeSpan timeout)
    {
        if (Status != GameStatus.Active)
        {
            throw new InvalidOperationException("The confirmation timeout can only be changed while the game is active.");
        }
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
        }
        ConfirmationTimeout = timeout;
    }

    /// <summary>Updates the assignment cooldown. Only valid while the game is active.</summary>
    public void UpdateAssignmentCooldown(int minutes)
    {
        if (Status != GameStatus.Active)
        {
            throw new InvalidOperationException("The assignment cooldown can only be changed while the game is active.");
        }
        if (minutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minutes), "Cooldown cannot be negative.");
        }
        AssignmentCooldownMinutes = minutes;
    }

    /// <summary>
    /// Updates the game settings that can only be changed before the game starts. Null values leave the
    /// corresponding setting unchanged, and each applied value is validated with the same rules as the
    /// constructor. <paramref name="currentPlayerCount"/> is the number of players already in the game and
    /// is used to prevent lowering <see cref="MaxPlayers"/> below it.
    /// </summary>
    public void UpdatePreStartSettings(
        int currentPlayerCount,
        int? maxPlayers = null,
        int? basePointsPerTag = null,
        TimeSpan? confirmationTimeout = null,
        int? assignmentCooldownMinutes = null,
        int? maxRerollsPerPlayer = null,
        int? comebackThresholdTags = null,
        int? comebackBonusPoints = null,
        int? comebackWindowHours = null,
        int? revengeBonusPoints = null,
        int? grudgeOfferExpiryHours = null,
        int? finalStretchHours = null)
    {
        if (Status != GameStatus.NotStarted)
        {
            throw new InvalidOperationException("Game settings can only be changed before the game starts.");
        }

        if (maxPlayers is int maxPlayersValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxPlayersValue, 3, nameof(maxPlayers));
            if (maxPlayersValue < currentPlayerCount)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPlayers), "Max players cannot be lower than the current player count.");
            }
            MaxPlayers = maxPlayersValue;
        }

        if (basePointsPerTag is int basePointsValue)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(basePointsValue, nameof(basePointsPerTag));
            BasePointsPerTag = basePointsValue;
        }

        if (confirmationTimeout is TimeSpan timeout)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero, nameof(confirmationTimeout));
            ConfirmationTimeout = timeout;
        }

        if (assignmentCooldownMinutes is int cooldown)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(cooldown, nameof(assignmentCooldownMinutes));
            AssignmentCooldownMinutes = cooldown;
        }

        if (maxRerollsPerPlayer is int rerolls)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(rerolls, nameof(maxRerollsPerPlayer));
            MaxRerollsPerPlayer = rerolls;
        }

        if (comebackThresholdTags is int thresholdTags)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(thresholdTags, 1, nameof(comebackThresholdTags));
            ComebackThresholdTags = thresholdTags;
        }

        if (comebackBonusPoints is int comebackBonus)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(comebackBonus, nameof(comebackBonusPoints));
            ComebackBonusPoints = comebackBonus;
        }

        if (comebackWindowHours is int comebackWindow)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(comebackWindow, 1, nameof(comebackWindowHours));
            ComebackWindowHours = comebackWindow;
        }

        if (revengeBonusPoints is int revengeBonus)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(revengeBonus, nameof(revengeBonusPoints));
            RevengeBonusPoints = revengeBonus;
        }

        if (grudgeOfferExpiryHours is int grudgeHours)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(grudgeHours, 1, nameof(grudgeOfferExpiryHours));
            GrudgeOfferExpiryHours = grudgeHours;
        }

        if (finalStretchHours is int finalStretch)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(finalStretch, 1, nameof(finalStretchHours));
            FinalStretchHours = finalStretch;
        }
    }
}
