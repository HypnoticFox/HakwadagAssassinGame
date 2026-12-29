using HakwadagAssassinGame.Core.Entities.Conditions;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>A condition paired with its English and Dutch display text.</summary>
public sealed record ConditionDescription(Condition Condition, string English, string Dutch);

/// <summary>
/// Produces the bilingual (English/Dutch) text for a feed story's condition slot.
/// Core remains language-neutral: these descriptions live in the application layer
/// and never expose the internal identifiers that the Core
/// <see cref="Condition.Describe"/> implementations may include.
/// </summary>
public static class ConditionDescriptions
{
    private static readonly IReadOnlyDictionary<string, string> MundaneActionDutch =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["eating"] = "eten",
            ["drinking"] = "drinken",
            ["sitting"] = "zitten",
            ["talking"] = "praten",
            ["walking"] = "lopen",
            ["laughing"] = "lachen",
        };

    /// <summary>
    /// Returns the English text for a condition.
    /// </summary>
    /// <param name="condition">The condition to describe.</param>
    /// <param name="specificPersonName">
    /// The display name of the specific person, when the condition names one and that
    /// name has been resolved; otherwise <see langword="null"/>.
    /// </param>
    public static string English(Condition condition, string? specificPersonName = null) => condition switch
    {
        AloneCondition => "Alone",
        WithSpecificPersonCondition => specificPersonName is null
            ? "With a specific person"
            : $"With {specificPersonName}",
        WithXPeopleCondition people => $"With at least {people.MinPeople} people",
        MundaneActionCondition action => action.Action,
        CustomCondition custom => custom.Description,
        _ => condition.Describe()
    };

    /// <summary>
    /// Returns the Dutch text for a condition.
    /// </summary>
    /// <param name="condition">The condition to describe.</param>
    /// <param name="specificPersonName">
    /// The display name of the specific person, when the condition names one and that
    /// name has been resolved; otherwise <see langword="null"/>.
    /// </param>
    public static string Dutch(Condition condition, string? specificPersonName = null) => condition switch
    {
        AloneCondition => "In je eentje",
        WithSpecificPersonCondition => specificPersonName is null
            ? "Met een specifieke persoon"
            : $"Samen met {specificPersonName}",
        WithXPeopleCondition people => $"Met minstens {people.MinPeople} personen",
        MundaneActionCondition action => MundaneActionDutch.GetValueOrDefault(action.Action, action.Action),
        CustomCondition custom => custom.Description,
        _ => condition.Describe()
    };

    /// <summary>
    /// Returns the English and Dutch text for a condition.
    /// </summary>
    /// <param name="condition">The condition to describe.</param>
    /// <param name="specificPersonName">
    /// The display name of the specific person, when the condition names one and that
    /// name has been resolved; otherwise <see langword="null"/>.
    /// </param>
    public static ConditionDescription Describe(
        Condition condition,
        string? specificPersonName = null) =>
        new(condition, English(condition, specificPersonName), Dutch(condition, specificPersonName));
}
