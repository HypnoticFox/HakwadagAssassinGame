using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>Pure rules for the comeback, revenge and badge mechanics. All rules take the current time explicitly.</summary>
public static class RevengeRules
{
    /// <summary>The rolling window in which a hunter's third confirmed tag earns the hat-trick badge.</summary>
    public static TimeSpan HatTrickWindow { get; } = TimeSpan.FromHours(24);

    /// <summary>Finds the active participating player with the highest score, or null when there is none.</summary>
    public static GamePlayer? FindLeader(IReadOnlyList<GamePlayer> memberships) =>
        memberships
            .Where(membership => membership.IsActive && membership.IsParticipating)
            .OrderByDescending(membership => membership.Score)
            .ThenBy(membership => membership.PlayerId)
            .FirstOrDefault();

    /// <summary>Gets the points between the leader and a player; zero when the player is the leader or does not participate.</summary>
    public static int GetLeaderGap(Game game, IReadOnlyList<GamePlayer> memberships, Guid playerId)
    {
        var membership = FindMembership(memberships, playerId);
        var leader = FindLeader(memberships);
        if (membership is null || leader is null)
        {
            return 0;
        }

        return Math.Max(0, leader.Score - membership.Score);
    }

    /// <summary>
    /// Determines whether a player is behind: the player is active and participating, is not the leader,
    /// and trails the leader by at least <see cref="Game.ComebackThresholdTags"/> tags in base points.
    /// </summary>
    public static bool IsBehind(Game game, IReadOnlyList<GamePlayer> memberships, Guid playerId)
    {
        var gap = GetLeaderGap(game, memberships, playerId);
        return gap > 0 && gap >= game.ComebackThresholdTags * game.BasePointsPerTag;
    }

    /// <summary>Determines that a player just entered a behind episode and has not been notified for it yet.</summary>
    public static bool ShouldNotifyBehind(bool isBehind, DateTimeOffset? behindNotifiedAt) =>
        isBehind && behindNotifiedAt is null;

    /// <summary>Determines that a player left a behind episode they had been notified about.</summary>
    public static bool HasBehindEpisodeEnded(bool isBehind, DateTimeOffset? behindNotifiedAt) =>
        !isBehind && behindNotifiedAt is not null;

    /// <summary>Converts a point gap to a whole number of base-point tags, counting at least one.</summary>
    public static int ToTagCount(Game game, int points)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);
        if (points == 0)
        {
            return 0;
        }

        return game.BasePointsPerTag <= 0 ? 1 : Math.Max(1, points / game.BasePointsPerTag);
    }

    /// <summary>
    /// Determines whether the game has been running for at least the comeback window. The passive
    /// comeback mechanisms (the comeback bonus and switch-to-revenge) apply only once the game is this
    /// old, so an early runaway leader cannot be mitigated this way. The active grudge and revenge
    /// flows are intentionally not gated by game age.
    /// </summary>
    public static bool IsComebackWindowElapsed(Game game, DateTimeOffset now) =>
        now - game.CreatedAt >= TimeSpan.FromHours(game.ComebackWindowHours);

    /// <summary>
    /// Determines whether a behind hunter qualifies for the comeback bonus: the game has been running
    /// for at least the comeback window, and the hunter's most recent confirmed tag is older than the
    /// comeback window, or the hunter never tagged.
    /// </summary>
    public static bool QualifiesForComebackBonus(
        Game game,
        IReadOnlyList<TagRecord> priorTags,
        Guid hunterId,
        DateTimeOffset completedAt)
    {
        var lastTagAt = priorTags
            .Where(tag => tag.IsConfirmed && tag.HunterId == hunterId)
            .Select(tag => (DateTimeOffset?)tag.CompletedAt)
            .Max();
        return IsComebackWindowElapsed(game, completedAt)
            && (lastTagAt is null || completedAt - lastTagAt.Value > TimeSpan.FromHours(game.ComebackWindowHours));
    }

    /// <summary>Calculates the bonus points for a completed tag. The comeback and revenge bonuses stack.</summary>
    public static int CalculateBonusPoints(Game game, bool isBehind, bool qualifiesForComeback, bool isRevenge)
    {
        var bonus = 0;
        if (isBehind && qualifiesForComeback)
        {
            bonus += game.ComebackBonusPoints;
        }

        if (isBehind && isRevenge)
        {
            bonus += game.RevengeBonusPoints;
        }

        return bonus;
    }

    /// <summary>Finds the most recent confirmed tag on a player, or null when nobody tagged them.</summary>
    public static TagRecord? FindMostRecentTagOn(IReadOnlyList<TagRecord> tags, Guid targetId) =>
        tags
            .Where(tag => tag.IsConfirmed && tag.TargetId == targetId)
            .OrderByDescending(tag => tag.CompletedAt)
            .ThenByDescending(tag => tag.Id)
            .FirstOrDefault();

    /// <summary>Finds the most recent confirmed tag by the given hunter on the given target, or null when none exists.</summary>
    public static TagRecord? FindMostRecentTagBy(IReadOnlyList<TagRecord> tags, Guid hunterId, Guid targetId) =>
        tags
            .Where(tag => tag.IsConfirmed && tag.HunterId == hunterId && tag.TargetId == targetId)
            .OrderByDescending(tag => tag.CompletedAt)
            .ThenByDescending(tag => tag.Id)
            .FirstOrDefault();

    /// <summary>
    /// Finds the players who currently owe the given player a tag-back. A tagger is outstanding when they
    /// have at least one confirmed tag on the player and the player's most recent confirmed tag on the tagger
    /// is older than the tagger's most recent tag on the player (a settled grudge drops out). Only active
    /// participating members are candidates, ordered most-recent-tag first.
    /// </summary>
    public static List<OutstandingGrudge> FindOutstandingGrudges(
        IReadOnlyList<TagRecord> tags,
        IReadOnlyList<GamePlayer> memberships,
        Guid playerId)
    {
        var activeIds = memberships
            .Where(membership => membership.IsActive && membership.IsParticipating)
            .Select(membership => membership.PlayerId)
            .ToHashSet();

        var mostRecentTagOnPlayer = new Dictionary<Guid, TagRecord>();
        var mostRecentTagByPlayer = new Dictionary<Guid, TagRecord>();
        foreach (var tag in tags)
        {
            if (!tag.IsConfirmed)
            {
                continue;
            }

            if (tag.TargetId == playerId
                && (!mostRecentTagOnPlayer.TryGetValue(tag.HunterId, out var current)
                    || IsNewer(tag, current)))
            {
                mostRecentTagOnPlayer[tag.HunterId] = tag;
            }

            if (tag.HunterId == playerId
                && (!mostRecentTagByPlayer.TryGetValue(tag.TargetId, out var currentBy)
                    || IsNewer(tag, currentBy)))
            {
                mostRecentTagByPlayer[tag.TargetId] = tag;
            }
        }

        var grudges = new List<OutstandingGrudge>();
        foreach (var (taggerId, tagOnPlayer) in mostRecentTagOnPlayer)
        {
            if (!activeIds.Contains(taggerId))
            {
                continue;
            }

            var tagBack = mostRecentTagByPlayer.GetValueOrDefault(taggerId);
            if (tagBack is null || tagOnPlayer.CompletedAt > tagBack.CompletedAt)
            {
                grudges.Add(new OutstandingGrudge(taggerId, tagOnPlayer.CompletedAt));
            }
        }

        return grudges
            .OrderByDescending(grudge => grudge.LastTaggedAt)
            .ThenBy(grudge => grudge.TaggerId)
            .ToList();
    }

    private static bool IsNewer(TagRecord candidate, TagRecord current) =>
        candidate.CompletedAt > current.CompletedAt
        || (candidate.CompletedAt == current.CompletedAt && candidate.Id.CompareTo(current.Id) > 0);

    /// <summary>
    /// Gets the number of completed mutual exchanges between two players before the current tag:
    /// the minimum of the hunter's and the target's prior confirmed tags on each other. A first tag-back
    /// (only one direction so far) yields zero, regardless of how many tags the other side already landed.
    /// </summary>
    public static int GetChainLevel(IReadOnlyList<TagRecord> priorTags, Guid hunterId, Guid targetId)
    {
        var backByHunter = priorTags.Count(tag =>
            tag.IsConfirmed && tag.HunterId == hunterId && tag.TargetId == targetId);
        var backByTarget = priorTags.Count(tag =>
            tag.IsConfirmed && tag.HunterId == targetId && tag.TargetId == hunterId);
        return Math.Min(backByHunter, backByTarget);
    }

    /// <summary>Determines whether the current tag is the hunter's third confirmed tag within the rolling hat-trick window.</summary>
    public static bool IsHatTrick(IReadOnlyList<TagRecord> priorTags, Guid hunterId, DateTimeOffset completedAt)
    {
        var windowStart = completedAt - HatTrickWindow;
        return priorTags.Count(tag => tag.IsConfirmed && tag.HunterId == hunterId && tag.CompletedAt > windowStart) == 2;
    }

    /// <summary>Determines whether a tag was completed within the final stretch before the scheduled end of the game.</summary>
    public static bool IsFinalStretch(Game game, DateTimeOffset completedAt) =>
        game.ScheduledEndAt is DateTimeOffset scheduledEndAt
        && completedAt >= scheduledEndAt - TimeSpan.FromHours(game.FinalStretchHours)
        && completedAt < scheduledEndAt;

    /// <summary>
    /// Evaluates the badges a hunter earns with a completed tag. The revenge family is exclusive:
    /// a tag-back earns Revenge, Feud or Vendetta depending on how many mutual exchanges the pair completed before.
    /// </summary>
    /// <param name="earnedBadges">The badge types the hunter has already earned this game; FinalHour is awarded at most once per game.</param>
    public static IReadOnlyList<BadgeType> EvaluateBadges(
        Game game,
        IReadOnlyList<TagRecord> priorTags,
        Guid hunterId,
        Guid targetId,
        DateTimeOffset completedAt,
        IReadOnlyList<BadgeType>? earnedBadges = null)
    {
        var badges = new List<BadgeType>();
        if (priorTags.All(tag => !tag.IsConfirmed))
        {
            badges.Add(BadgeType.FirstBlood);
        }

        var chainLevel = GetChainLevel(priorTags, hunterId, targetId);
        if (priorTags.Any(tag => tag.IsConfirmed && tag.HunterId == targetId && tag.TargetId == hunterId))
        {
            badges.Add(chainLevel switch
            {
                0 => BadgeType.Revenge,
                1 => BadgeType.Feud,
                _ => BadgeType.Vendetta,
            });
        }

        if (IsFinalStretch(game, completedAt)
            && (earnedBadges is null || !earnedBadges.Contains(BadgeType.FinalHour)))
        {
            badges.Add(BadgeType.FinalHour);
        }

        if (IsHatTrick(priorTags, hunterId, completedAt))
        {
            badges.Add(BadgeType.HatTrick);
        }

        return badges;
    }

    /// <summary>
    /// Finds the tag a player may take revenge on: the most recent confirmed tag on the player, provided
    /// it landed after the player's most recent completed assignment was assigned (or the player never
    /// completed one). A tag that landed while the player held no assignment is therefore just as fresh
    /// as one that landed during an assignment; the player decides on it once that assignment completes.
    /// </summary>
    public static TagRecord? FindFreshGrudge(IReadOnlyList<TagRecord> tags, Guid playerId)
    {
        var lastCompletedAssignmentAssignedAt = tags
            .Where(tag => tag.HunterId == playerId)
            .Select(tag => (DateTimeOffset?)tag.AssignmentAssignedAt)
            .Max();
        var tagger = FindMostRecentTagOn(tags, playerId);
        if (tagger is null)
        {
            return null;
        }

        return lastCompletedAssignmentAssignedAt is null || tagger.CompletedAt > lastCompletedAssignmentAssignedAt.Value
            ? tagger
            : null;
    }

    /// <summary>
    /// Finds the hunter's most recent completed assignment, represented by its resolved tag, or null
    /// when the hunter has not completed an assignment yet. Denied tags are included because they
    /// also complete their assignment.
    /// </summary>
    public static TagRecord? FindMostRecentCompletedAssignment(IReadOnlyList<TagRecord> tags, Guid hunterId) =>
        tags
            .Where(tag => tag.HunterId == hunterId)
            .OrderByDescending(tag => tag.CompletedAt)
            .ThenByDescending(tag => tag.Id)
            .FirstOrDefault();

    private static GamePlayer? FindMembership(IReadOnlyList<GamePlayer> memberships, Guid playerId) =>
        memberships.FirstOrDefault(membership =>
            membership.PlayerId == playerId && membership.IsActive && membership.IsParticipating);
}

/// <summary>A player who owes the given hunter a tag-back, and when they most recently tagged the hunter.</summary>
/// <param name="TaggerId">The outstanding tagger.</param>
/// <param name="LastTaggedAt">When the tagger most recently tagged the hunter.</param>
public sealed record OutstandingGrudge(Guid TaggerId, DateTimeOffset LastTaggedAt);
