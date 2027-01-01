using System.Globalization;
using System.Runtime.CompilerServices;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;

[assembly: InternalsVisibleTo("HakwadagAssassinGame.Tests")]

namespace HakwadagAssassinGame.Application.Services;

public static class ServiceHelpers
{
    private const int ConditionsPerAssignment = 2;

    private static readonly string[] MundaneActions = ["eating", "drinking", "sitting", "talking", "walking", "laughing"];

    public static async Task<Player> RequirePlayerAsync(
        IPlayerRepository repository,
        Guid playerId,
        CancellationToken cancellationToken) =>
        await repository.GetByIdAsync(playerId, cancellationToken)
        ?? throw new PlayerNotFoundException(playerId);

    public static async Task<Game> RequireGameAsync(
        IGameRepository repository,
        Guid gameId,
        CancellationToken cancellationToken) =>
        await repository.GetByIdAsync(gameId, cancellationToken)
        ?? throw new GameNotFoundException(gameId);

    public static async Task<GamePlayer> RequireMembershipAsync(
        IGamePlayerRepository repository,
        Guid gameId,
        Guid playerId,
        CancellationToken cancellationToken) =>
        await repository.GetAsync(gameId, playerId, cancellationToken)
        ?? throw new UnauthorizedException("The player is not a member of this game.");

    public static bool IsAdmin(GamePlayer membership) =>
        membership.Role is GameRole.Creator or GameRole.CoAdmin;

    /// <summary>
    /// Returns the timestamp that anchors a hunter's assignment cooldown: the later of their most
    /// recent assignment time and their last abandonment. When neither exists the cooldown has
    /// already elapsed, represented by the earliest representable instant.
    /// </summary>
    public static DateTimeOffset CooldownAnchor(Assignment? latest, GamePlayer? membership)
    {
        var assignedAt = latest?.AssignedAt;
        var abandonedAt = membership?.LastAbandonedAt;
        if (assignedAt is not null && abandonedAt is not null)
        {
            return assignedAt > abandonedAt ? assignedAt.Value : abandonedAt.Value;
        }

        return assignedAt ?? abandonedAt ?? DateTimeOffset.MinValue;
    }

    /// <summary>
    /// Draws exactly <see cref="ConditionsPerAssignment"/> conditions for an assignment. Templates
    /// equivalent to any of <paramref name="excludedConditions"/> (used when rerolling) are left out of
    /// the pool. When that leaves fewer than <see cref="ConditionsPerAssignment"/> candidates the full
    /// library is used instead, preferring templates that don't repeat an excluded condition. Only when
    /// the library has fewer than <see cref="ConditionsPerAssignment"/> distinct templates does the same
    /// condition appear more than once on one assignment.
    /// </summary>
    public static async Task<List<Condition>> CreateConditions(
        Guid gameId,
        Guid hunterId,
        Guid targetId,
        IReadOnlyList<Player> players,
        IConditionLibrary library,
        CancellationToken cancellationToken,
        IReadOnlyList<Condition>? excludedConditions = null)
    {
        var templates = await library.GetAsync(gameId, cancellationToken);
        if (templates.Count == 0)
        {
            templates = [AloneCondition.Create()];
        }

        var filtered = excludedConditions is { Count: > 0 }
            ? templates
                .Where(template => excludedConditions.All(current => !MatchesTemplate(template, current)))
                .ToList()
            : templates.ToList();
        var pool = filtered.Count >= ConditionsPerAssignment ? filtered : templates.ToList();
        var preferred = excludedConditions is { Count: > 0 }
            ? pool.Where(template => excludedConditions.All(current => !MatchesTemplate(template, current))).ToList()
            : pool;

        var selected = preferred
            .OrderBy(_ => Random.Shared.Next())
            .Take(ConditionsPerAssignment)
            .ToList();
        foreach (var template in pool.OrderBy(_ => Random.Shared.Next()))
        {
            if (selected.Count == ConditionsPerAssignment)
            {
                break;
            }

            if (!selected.Contains(template))
            {
                selected.Add(template);
            }
        }

        while (selected.Count < ConditionsPerAssignment)
        {
            selected.Add(pool[Random.Shared.Next(pool.Count)]);
        }

        var otherPlayers = players.Where(player => player.Id != hunterId && player.Id != targetId).ToArray();
        return selected.Select(condition => CloneCondition(condition, otherPlayers)).ToList();
    }

    /// <summary>
    /// Decides whether a library template produces the same condition as an existing assignment
    /// condition: the same type and, for parameterized conditions, the same parameters. A specific
    /// person template without a chosen person matches any specific-person condition because cloning
    /// picks a random person.
    /// </summary>
    internal static bool MatchesTemplate(Condition template, Condition current)
    {
        if (template.Type != current.Type)
        {
            return false;
        }

        return (template, current) switch
        {
            (WithSpecificPersonCondition t, WithSpecificPersonCondition c)
                => t.TargetPersonId is null || t.TargetPersonId == c.TargetPersonId,
            (WithXPeopleCondition t, WithXPeopleCondition c) => t.MinPeople == c.MinPeople,
            (MundaneActionCondition t, MundaneActionCondition c)
                => string.Equals(t.Action, c.Action, StringComparison.Ordinal),
            (CustomCondition t, CustomCondition c)
                => string.Equals(t.Description, c.Description, StringComparison.Ordinal),
            _ => true
        };
    }

    /// <summary>
    /// Maps an assignment. A revenge target makes a normal assignment switchable to revenge, subject to the
    /// caller's <paramref name="canSwitchToRevenge"/> decision (which is additionally gated on game age).
    /// </summary>
    public static AssignmentDto MapAssignment(
        Assignment assignment,
        Player target,
        IReadOnlyList<Player> players,
        int rerollsRemaining = 0,
        Player? revengeTarget = null,
        List<RevengeCandidateDto>? revengeCandidates = null,
        bool canSwitchToRevenge = false) =>
        new(
            assignment.Id,
            new TargetDto(target.Id, target.DisplayName, target.AvatarUrl),
            assignment.Conditions.Select(condition => MapCondition(condition, players)).ToList(),
            assignment.AssignedAt,
            rerollsRemaining,
            assignment.IsRevenge,
            canSwitchToRevenge,
            revengeTarget is null ? null : new TargetDto(revengeTarget.Id, revengeTarget.DisplayName, revengeTarget.AvatarUrl),
            revengeCandidates);

    public static ConditionDto MapCondition(Condition condition, IReadOnlyList<Player> players) => condition switch
    {
        WithSpecificPersonCondition specific => new(
            specific.Id,
            specific.Type,
            specific.Describe(),
            specific.TargetPersonId is Guid id
                ? players.FirstOrDefault(player => player.Id == id)?.DisplayName
                : null,
            null,
            null),
        MundaneActionCondition action => new(action.Id, action.Type, action.Describe(), null, action.Action, null),
        WithXPeopleCondition people => new(people.Id, people.Type, people.Describe(), null, null, people.MinPeople),
        _ => new(condition.Id, condition.Type, condition.Describe(), null, null, null)
    };

    public static ConditionFragment MapConditionFragment(Condition condition, IReadOnlyList<Player> players) =>
        condition switch
        {
            WithSpecificPersonCondition specific when specific.TargetPersonId is Guid id
                && players.FirstOrDefault(player => player.Id == id) is { } person =>
                new("condition.withSpecificPerson", new Dictionary<string, string>
                {
                    ["name"] = person.DisplayName
                }),
            WithSpecificPersonCondition => new("condition.withSpecificPersonDefault", null),
            AloneCondition => new("condition.alone", null),
            WithXPeopleCondition people => new("condition.withXPeople", new Dictionary<string, string>
            {
                ["count"] = people.MinPeople.ToString(CultureInfo.InvariantCulture)
            }),
            MundaneActionCondition action => new("condition.duringAction", new Dictionary<string, string>
            {
                ["action"] = action.Action
            }),
            CustomCondition custom => new("condition.raw", new Dictionary<string, string>
            {
                ["text"] = custom.Description
            }),
            _ => new("condition.raw", new Dictionary<string, string>
            {
                ["text"] = condition.Describe()
            })
        };

    public static IReadOnlyList<ConditionDescription> DescribeConditions(
        IReadOnlyList<Condition> conditions,
        IReadOnlyList<Player> players) =>
        conditions
            .Select(condition =>
            {
                string? specificPersonName = null;
                if (condition is WithSpecificPersonCondition specific
                    && specific.TargetPersonId is Guid personId)
                {
                    specificPersonName = players
                        .FirstOrDefault(player => player.Id == personId)
                        ?.DisplayName;
                }

                return ConditionDescriptions.Describe(condition, specificPersonName);
            })
            .ToArray();

    public static PushTemplate CreateAssignmentPushTemplate(
        string targetName,
        IReadOnlyList<ConditionDescription> conditions,
        IReadOnlyList<Player> players,
        string url)
    {
        var english = string.Join("; ", conditions.Select(condition => condition.English));
        var dutch = string.Join("; ", conditions.Select(condition => condition.Dutch));
        return new PushTemplate(
            "push.assignment",
            new Dictionary<string, string>
            {
                ["target"] = targetName,
                ["conditions"] = english,
                ["conditionsNl"] = dutch
            },
            "New assignment",
            $"You have a new target: {targetName}. Conditions: {english}.",
            url,
            conditions.Select(condition => MapConditionFragment(condition.Condition, players)).ToArray());
    }

    public static TagSubmissionDto MapTag(Core.Entities.TagSubmission submission) => new(
        submission.Id,
        submission.AssignmentId,
        submission.HunterId,
        submission.TargetId,
        submission.ConditionId,
        submission.Status,
        submission.SubmittedAt,
        submission.ResolvedAt);

    public static TagSubmissionDto MapTag(
        Core.Entities.TagSubmission submission,
        Assignment? assignment,
        IReadOnlyList<Player> players)
    {
        var condition = assignment?.Conditions.FirstOrDefault(item => item.Id == submission.ConditionId);
        return MapTag(submission) with
        {
            Condition = condition is null ? null : MapConditionFragment(condition, players)
        };
    }

    public static List<Guid> CreateDerangement(IReadOnlyList<GamePlayer> memberships)
    {
        var players = memberships.Where(membership => membership.IsActive && membership.IsParticipating).Select(membership => membership.PlayerId).ToList();
        if (players.Count < 3)
        {
            throw new InvalidGameStateException("At least three participating players are required.");
        }

        var targets = players.ToList();
        do
        {
            targets = targets.OrderBy(_ => Random.Shared.Next()).ToList();
        } while (targets.Select((target, index) => target == players[index]).Any(static fixedPoint => fixedPoint));

        return targets;
    }

    public static Condition CloneCondition(Condition condition, IReadOnlyList<Player> otherPlayers) => condition switch
    {
        WithSpecificPersonCondition => WithSpecificPersonCondition.Create(
            otherPlayers.Count == 0 ? null : otherPlayers[Random.Shared.Next(otherPlayers.Count)].Id),
        AloneCondition => AloneCondition.Create(),
        WithXPeopleCondition people => WithXPeopleCondition.Create(people.MinPeople),
        MundaneActionCondition => MundaneActionCondition.Create(MundaneActions[Random.Shared.Next(MundaneActions.Length)]),
        CustomCondition custom => CustomCondition.Create(custom.Description),
        _ => AloneCondition.Create()
    };
}
