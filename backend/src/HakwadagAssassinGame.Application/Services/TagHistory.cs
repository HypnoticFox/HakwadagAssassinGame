using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>
/// A resolved tag of a game, ordered by completion time. Denied tags resolve their assignment
/// without counting as a tag, so they are kept for assignment-completion checks only.
/// </summary>
/// <param name="AssignmentAssignedAt">When the hunter's assignment that this tag resolved was assigned.</param>
/// <param name="IsRevenge">Whether the assignment that this tag resolved was a revenge assignment.</param>
public sealed record TagRecord(
    Guid Id,
    Guid AssignmentId,
    Guid HunterId,
    Guid TargetId,
    TagStatus Status,
    DateTimeOffset CompletedAt,
    DateTimeOffset AssignmentAssignedAt,
    bool IsRevenge)
{
    /// <summary>Gets a value indicating whether the tag was confirmed.</summary>
    public bool IsConfirmed => Status == TagStatus.Confirmed;
}

/// <summary>Loads the resolved tags of a game from the assignments' tag submissions.</summary>
public static class TagHistory
{
    /// <summary>Gets all resolved tags of a game, newest first.</summary>
    public static async Task<IReadOnlyList<TagRecord>> LoadAsync(
        IAssignmentRepository assignmentRepository,
        ITagSubmissionRepository tagRepository,
        Guid gameId,
        CancellationToken cancellationToken)
    {
        var records = new List<TagRecord>();
        foreach (var assignment in await assignmentRepository.GetByGameIdAsync(gameId, cancellationToken))
        {
            foreach (var tag in await tagRepository.GetByAssignmentIdAsync(assignment.Id, cancellationToken))
            {
                if (tag.Status != TagStatus.Pending && tag.ResolvedAt is DateTimeOffset resolvedAt)
                {
                    records.Add(new TagRecord(
                        tag.Id,
                        tag.AssignmentId,
                        tag.HunterId,
                        tag.TargetId,
                        tag.Status,
                        resolvedAt,
                        assignment.AssignedAt,
                        assignment.IsRevenge));
                }
            }
        }

        return records
            .OrderByDescending(record => record.CompletedAt)
            .ThenByDescending(record => record.Id)
            .ToArray();
    }
}
