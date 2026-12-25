namespace HakwadagAssassinGame.Core.Models;

/// <summary>One localized fragment of an assignment condition.</summary>
public sealed record ConditionFragment(
    string Key,
    IReadOnlyDictionary<string, string>? Params);

/// <summary>A keyed push message with an English fallback for older clients.</summary>
public sealed record PushTemplate(
    string Key,
    IReadOnlyDictionary<string, string>? Params,
    string FallbackTitle,
    string FallbackBody,
    string? Url,
    IReadOnlyList<ConditionFragment>? Conditions = null);
