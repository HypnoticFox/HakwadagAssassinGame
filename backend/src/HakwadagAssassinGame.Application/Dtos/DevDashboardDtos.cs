using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Dtos;

/// <summary>Summary of a game for the dev dashboard.</summary>
public record DevGameSummaryDto(
    Guid Id,
    string Name,
    string InviteCode,
    GameStatus Status,
    int PlayerCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ScheduledEndAt);

/// <summary>Player membership in a game for the dev dashboard.</summary>
public record DevPlayerInGameDto(
    Guid PlayerId,
    string Email,
    string DisplayName,
    GameRole Role,
    int Score,
    bool IsActive,
    bool IsParticipating);

/// <summary>Assignment in a game for the dev dashboard.</summary>
public record DevAssignmentDto(
    Guid Id,
    Guid HunterId,
    string HunterName,
    Guid TargetId,
    string TargetName,
    AssignmentStatus Status,
    DateTimeOffset AssignedAt,
    List<ConditionDto> Conditions);

/// <summary>Tag submission in a game for the dev dashboard.</summary>
public record DevTagSubmissionDto(
    Guid Id,
    Guid AssignmentId,
    Guid HunterId,
    string HunterName,
    Guid TargetId,
    string TargetName,
    TagStatus Status,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? ResolvedAt);

/// <summary>Request to submit a tag on behalf of a player (dev-only).</summary>
/// <param name="SubmittedAt">Optional submission time used to backdate the tag and its assignment history.</param>
public record DevSubmitTagRequest(
    Guid PlayerId,
    Guid AssignmentId,
    Guid ConditionId,
    DateTimeOffset? SubmittedAt = null);

/// <summary>Request to confirm a tag on behalf of its target (dev-only).</summary>
/// <param name="ResolvedAt">Optional resolution time used to backdate the tag and its derived mechanics.</param>
public record DevConfirmTagRequest(DateTimeOffset? ResolvedAt = null);

/// <summary>Request to create and optionally confirm a backdated tag between two players (dev-only).</summary>
public record DevBackdatedTagRequest(
    Guid HunterId,
    Guid TargetId,
    Guid? ConditionId,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? ResolvedAt = null,
    bool? AutoConfirm = null);

/// <summary>Request to set a player's score directly (dev-only).</summary>
public record DevSetScoreRequest(int Score);

/// <summary>Request to set a game's scheduled end time (dev-only).</summary>
public record DevSetScheduledEndRequest(DateTimeOffset? EndsAt);

/// <summary>Request to move a game's start (creation) time back by the given number of hours (dev-only).</summary>
public record DevSetCreatedAtRequest(double HoursAgo);

/// <summary>Result of forcing the next assignment for a player (dev-only).</summary>
public record DevForceAssignmentResultDto(AssignmentDto? Assignment, GrudgeOfferDto? GrudgeOffer);

/// <summary>Request to append synthetic stories to a game's feed (dev-only).</summary>
/// <param name="Count">Number of entries to append (default 50, capped at 200).</param>
public record DevSeedFeedRequest(int? Count);
