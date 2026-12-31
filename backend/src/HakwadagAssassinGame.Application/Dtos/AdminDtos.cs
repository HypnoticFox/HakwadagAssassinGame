namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Identifies a player to promote to co-admin.</summary>
public record AddAdminRequest(Guid PlayerId);

/// <summary>Describes a safe-time block to add.</summary>
public record AddSafeTimeBlockRequest(DateTimeOffset StartTime, DateTimeOffset EndTime);

/// <summary>Describes a custom condition to add to a game's condition library.</summary>
public record AddCustomConditionRequest(string Description);

/// <summary>Updates the scheduled duration of a game before it starts.</summary>
public record UpdateDurationRequest(int DurationHours);

/// <summary>Extends the remaining time of an active game.</summary>
public record ExtendDurationRequest(int Minutes);

/// <summary>Updates the confirmation timeout for tag submissions.</summary>
public record UpdateConfirmationTimeoutRequest(int Minutes);

/// <summary>Updates the assignment cooldown.</summary>
public record UpdateAssignmentCooldownRequest(int Minutes);

/// <summary>Updates the game settings that can only be changed before the game starts. Null fields are left unchanged.</summary>
public record UpdatePreStartSettingsRequest(
    int? MaxPlayers = null,
    int? BasePointsPerTag = null,
    int? ConfirmationTimeoutMinutes = null,
    int? AssignmentCooldownMinutes = null,
    int? MaxRerollsPerPlayer = null,
    int? ComebackThresholdTags = null,
    int? ComebackBonusPoints = null,
    int? ComebackWindowHours = null,
    int? RevengeBonusPoints = null,
    int? GrudgeOfferExpiryHours = null,
    int? FinalStretchHours = null);
