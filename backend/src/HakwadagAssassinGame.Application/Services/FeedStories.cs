using System.Globalization;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>Builds the finished English stories stored in the game feed.</summary>
public static class FeedStories
{
    private static readonly string[] TagConfirmedTemplates =
    [
        "{target} never saw {hunter} coming — condition fulfilled ({condition}), {timeOfDay}.",
        "After {day}, {hunter} finally struck: {condition}. {target} has been tagged.",
        "{hunter} caught {target} {timeOfDay} — {condition}.",
        "The hunt is over: {hunter} tagged {target} on {day} — {condition}.",
        "A confirmed tag! {hunter} caught {target} {timeOfDay}; {condition} did the trick.",
        "{target} has been tagged by {hunter}; the condition was met: {condition}.",
        "On {day}, {hunter} turned the condition ({condition}) into a tag on {target}."
    ];

    private static readonly string[] TagDeniedTemplates =
    [
        "Denied! Someone tried to tag {target} — and failed.",
        "The tag attempt on {target} was denied {timeOfDay}; the hunter remains a mystery.",
        "Someone's tag on {target} didn't stick — a mystery for {day}.",
        "No tag for {target} this time: someone's claim was denied.",
        "The claim that {target} was tagged did not pass review.",
        "Someone made a move on {target}, but the tag was denied {timeOfDay}.",
        "On {day}, a tag attempt on {target} was ruled out; the hunter stays unknown."
    ];

    private static readonly string[] LeadChangeTemplates =
    [
        "{newLeader} overtakes {oldLeader} for the lead!",
        "{newLeader} moves ahead of {oldLeader} on the leaderboard.",
        "{newLeader} edges past {oldLeader} to claim first place {timeOfDay}.",
        "The standings shift: {newLeader} now leads, ahead of {oldLeader}.",
        "{newLeader} takes the top spot from {oldLeader} {day}.",
        "A new pace-setter! {newLeader} passes {oldLeader} for the lead."
    ];

    private static readonly string[] FirstLeadTemplates =
    [
        "{newLeader} takes the lead!",
        "{newLeader} climbs into first place {timeOfDay}.",
        "The leaderboard has a new front-runner: {newLeader}.",
        "{newLeader} claims the top spot {day}.",
        "A new pace-setter! {newLeader} moves into the lead.",
        "{newLeader} is now setting the pace at the top of the standings."
    ];

    /// <summary>Creates a randomly selected confirmed-tag story with all slots filled.</summary>
    public static string CreateTagConfirmed(
        string hunter,
        string target,
        string condition,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        var template = Pick(TagConfirmedTemplates);
        return Fill(template,
            ("hunter", hunter),
            ("target", target),
            ("condition", condition),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
    }

    /// <summary>Creates a randomly selected denied-tag story that keeps the hunter anonymous.</summary>
    public static string CreateTagDenied(
        string target,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        var template = Pick(TagDeniedTemplates);
        return Fill(template,
            ("target", target),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
    }

    /// <summary>Creates a randomly selected story for a new or replaced game leader.</summary>
    public static string CreateLeadChange(
        string newLeader,
        string? oldLeader,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(oldLeader))
        {
            return Fill(Pick(FirstLeadTemplates),
                ("newLeader", newLeader),
                ("timeOfDay", GetTimeOfDay(createdAt)),
                ("day", GetGameDay(gameCreatedAt, createdAt)));
        }

        return Fill(Pick(LeadChangeTemplates),
            ("newLeader", newLeader),
            ("oldLeader", oldLeader),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
    }

    private static readonly string[] BadgeTemplates =
    [
        "{hunter} earns the {badge} badge: {detail}.",
        "{badge} for {hunter} — {detail}!",
        "{hunter} unlocks {badge}: {detail}."
    ];

    private static readonly string[] FirstBloodDetails =
    [
        "the very first tag of the game: {hunter} catches {target}",
        "{hunter} opens the score by tagging {target}",
        "the scoreboard opens with {hunter}'s tag on {target}"
    ];

    private static readonly string[] RevengeDetails =
    [
        "{hunter} repays {target} for an earlier tag",
        "{hunter} gets even with {target}",
        "what {target} started, {hunter} finished"
    ];

    private static readonly string[] FeudDetails =
    [
        "the feud between {hunter} and {target} keeps growing",
        "{hunter} and {target} keep tagging each other back",
        "nobody backs down: {hunter} tags {target} again"
    ];

    private static readonly string[] VendettaDetails =
    [
        "the vendetta between {hunter} and {target} is in full swing",
        "{hunter} and {target} just will not let it go",
        "the rivalry of {hunter} and {target} reaches a new high"
    ];

    private static readonly string[] FinalHourDetails =
    [
        "{hunter} tags {target} in the closing stretch of the game",
        "with the clock running out, {hunter} catches {target}",
        "a last-minute strike: {hunter} takes down {target} before the end"
    ];

    private static readonly string[] HatTrickDetails =
    [
        "{hunter} completes a hat-trick with a tag on {target}",
        "three in a day! {hunter}'s tag on {target} completes the set",
        "{hunter} makes it a hat-trick by tagging {target}"
    ];

    /// <summary>Creates a randomly selected badge story with all slots filled.</summary>
    public static string CreateBadgeAwarded(
        BadgeType badge,
        string hunter,
        string target,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        var detail = badge switch
        {
            BadgeType.FirstBlood => Pick(FirstBloodDetails),
            BadgeType.Revenge => Pick(RevengeDetails),
            BadgeType.Feud => Pick(FeudDetails),
            BadgeType.Vendetta => Pick(VendettaDetails),
            BadgeType.FinalHour => Pick(FinalHourDetails),
            _ => Pick(HatTrickDetails)
        };
        return Fill(Pick(BadgeTemplates),
            ("badge", GetBadgeName(badge)),
            ("detail", detail),
            ("hunter", hunter),
            ("target", target),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
    }

    /// <summary>Gets the display name of a badge.</summary>
    public static string GetBadgeName(BadgeType badge) => badge switch
    {
        BadgeType.FirstBlood => "First Blood",
        BadgeType.Revenge => "Revenge",
        BadgeType.Feud => "Feud",
        BadgeType.Vendetta => "Vendetta",
        BadgeType.FinalHour => "Final Hour",
        _ => "Hat-Trick"
    };

    private static string Pick(IReadOnlyList<string> templates) =>
        templates[Random.Shared.Next(templates.Count)];

    private static string Fill(string template, params (string Name, string Value)[] slots)
    {
        foreach (var (name, value) in slots)
        {
            template = template.Replace($"{{{name}}}", OneLine(value), StringComparison.Ordinal);
        }

        return template;
    }

    private static string OneLine(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string GetTimeOfDay(DateTimeOffset createdAt)
    {
        // Use the server's local time rather than UTC so time-of-day flavor
        // matches what players actually experience.
        var hour = createdAt.LocalDateTime.Hour;
        return hour switch
        {
            0 => "at midnight",
            >= 1 and < 5 => "in the early morning",
            >= 5 and < 12 => "in the morning",
            12 => "at noon",
            >= 13 and < 17 => "in the afternoon",
            >= 17 and < 21 => "in the evening",
            _ => "at night"
        };
    }

    private static string GetGameDay(DateTimeOffset gameCreatedAt, DateTimeOffset createdAt)
    {
        var elapsedDays = (createdAt.UtcDateTime.Date - gameCreatedAt.UtcDateTime.Date).Days;
        var gameDay = Math.Max(1, elapsedDays + 1);
        return $"day {gameDay.ToString(CultureInfo.InvariantCulture)} of the game";
    }
}
