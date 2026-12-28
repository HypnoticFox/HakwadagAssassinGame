using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Describes the current assignment of a hunter.</summary>
/// <param name="IsRevenge">Whether the assignment targets the player who tagged the hunter.</param>
/// <param name="CanSwitchToRevenge">Whether the hunter may switch this assignment to a revenge assignment; only meaningful for normal assignments.</param>
/// <param name="RevengeTarget">The most recent outstanding tagger the hunter would take revenge on when switching is possible; otherwise null.</param>
/// <param name="RevengeCandidates">All outstanding taggers the hunter may take revenge on, most recent first; null when switching is not possible.</param>
public record AssignmentDto(
    Guid Id,
    TargetDto Target,
    List<ConditionDto> Conditions,
    DateTimeOffset AssignedAt,
    int RerollsRemaining = 0,
    bool IsRevenge = false,
    bool CanSwitchToRevenge = false,
    TargetDto? RevengeTarget = null,
    List<RevengeCandidateDto>? RevengeCandidates = null);

/// <summary>
/// Describes when a player can receive their next assignment. Null means the player already has an active assignment.
/// When a revenge offer is open, <paramref name="AvailableAt"/> is the time the offer expires and a normal assignment is created.
/// </summary>
public record NextAssignmentAvailabilityDto(DateTimeOffset? AvailableAt, GrudgeOfferDto? GrudgeOffer = null);

/// <summary>A pending offer to take revenge on one of the players who owe the player a tag-back.</summary>
/// <param name="Candidates">The eligible targets, most recent tagger first.</param>
public record GrudgeOfferDto(List<GrudgeCandidateDto> Candidates, DateTimeOffset OfferedAt, DateTimeOffset ExpiresAt);

/// <summary>A player the hunter may take revenge on, with when they most recently tagged the hunter.</summary>
public record GrudgeCandidateDto(Guid Id, string DisplayName, DateTimeOffset LastTaggedAt);

/// <summary>A revenge candidate on an assignment, including the avatar for display.</summary>
public record RevengeCandidateDto(Guid Id, string DisplayName, string? AvatarUrl, DateTimeOffset LastTaggedAt);

/// <summary>Public target data.</summary>
public record TargetDto(Guid Id, string DisplayName, string? AvatarUrl);

/// <summary>Optionally selects a specific candidate when claiming or switching to a revenge assignment.</summary>
public record RevengeTargetRequest(Guid? TargetPlayerId = null);

/// <summary>Describes an assignment condition.</summary>
public record ConditionDto(
    Guid Id,
    ConditionType Type,
    string Description,
    string? TargetPersonName,
    string? Action,
    int? MinPeople);
