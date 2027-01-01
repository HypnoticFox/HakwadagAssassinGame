using HakwadagAssassinGame.Core.Entities;

namespace HakwadagAssassinGame.Core.Interfaces;

/// <summary>Provides persistence operations for tag submissions.</summary>
public interface ITagSubmissionRepository
{
    /// <summary>Gets a submission by identifier.</summary>
    Task<TagSubmission?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Gets pending submissions for a target.</summary>
    Task<IReadOnlyList<TagSubmission>> GetPendingByTargetIdAsync(Guid targetId, CancellationToken cancellationToken = default);

    /// <summary>Gets pending submissions by hunter.</summary>
    Task<IReadOnlyList<TagSubmission>> GetPendingByHunterIdAsync(Guid hunterId, CancellationToken cancellationToken = default);

    /// <summary>Gets all pending submissions across all games.</summary>
    Task<IReadOnlyList<TagSubmission>> GetAllPendingAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets all submissions for an assignment.</summary>
    Task<IReadOnlyList<TagSubmission>> GetByAssignmentIdAsync(Guid assignmentId, CancellationToken cancellationToken = default);

    /// <summary>Adds a tag submission.</summary>
    Task AddAsync(TagSubmission submission, CancellationToken cancellationToken = default);

    /// <summary>Updates a tag submission.</summary>
    Task UpdateAsync(TagSubmission submission, CancellationToken cancellationToken = default);

    /// <summary>Deletes a tag submission and its indexes.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
