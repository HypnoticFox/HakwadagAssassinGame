using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Describes the current assignment of a hunter.</summary>
/// <param name="IsRevenge">Whether the assignment targets the player who tagged the hunter.</param>
/// <param name="CanSwitchToRevenge">Whether the hunter may switch this assignment to a revenge assignment; only meaningful for normal assignments.</param>
/// <param name="RevengeTarget">The player the hunter would take revenge on when switching is possible; otherwise null.</param>
public record AssignmentDto(
    Guid Id,
    TargetDto Target,
    List<ConditionDto> Conditions,
    DateTimeOffset AssignedAt,
    int RerollsRemaining = 0,
    bool IsRevenge = false,
    bool CanSwitchToRevenge = false,
    TargetDto? RevengeTarget = null);

/// <summary>
/// Describes when a player can receive their next assignment. Null means the player already has an active assignment.
/// When a revenge offer is open, <paramref name="AvailableAt"/> is the time the offer expires and a normal assignment is created.
/// </summary>
public record NextAssignmentAvailabilityDto(DateTimeOffset? AvailableAt, GrudgeOfferDto? GrudgeOffer = null);

/// <summary>A pending offer to take revenge on the player who most recently tagged the player.</summary>
public record GrudgeOfferDto(Guid TaggerPlayerId, string TaggerDisplayName, DateTimeOffset OfferedAt, DateTimeOffset ExpiresAt);

/// <summary>Public target data.</summary>
public record TargetDto(Guid Id, string DisplayName, string? AvatarUrl);

/// <summary>Describes an assignment condition.</summary>
public record ConditionDto(
    Guid Id,
    ConditionType Type,
    string Description,
    string? TargetPersonName,
    string? Action,
    int? MinPeople);
