using System.Globalization;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Application.Services;

/// <summary>A finished feed story rendered in both supported languages.</summary>
public sealed record FeedStory(string English, string Dutch);

/// <summary>Builds the finished English and Dutch stories stored in the game feed.</summary>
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

    private static readonly string[] TagConfirmedTemplatesNl =
    [
        "{target} zag {hunter} helemaal niet aankomen — voorwaarde vervuld ({condition}), {timeOfDay}.",
        "Na {day} sloeg {hunter} eindelijk toe: {condition}. {target} is getagd.",
        "{hunter} tagde {target} {timeOfDay} — {condition}.",
        "De jacht zit erop: {hunter} tagde {target} op {day} — {condition}.",
        "Tag bevestigd! {hunter} tagde {target} {timeOfDay}; {condition} deed de truc.",
        "{target} is getagd door {hunter}; er werd voldaan aan de voorwaarde: {condition}.",
        "Op {day} maakte {hunter} van de voorwaarde ({condition}) een tag op {target}."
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

    private static readonly string[] TagDeniedTemplatesNl =
    [
        "Afgewezen! Iemand probeerde {target} te taggen — en faalde.",
        "De tagpoging op {target} werd {timeOfDay} afgewezen; de jager blijft een mysterie.",
        "Iemands tag op {target} hield geen stand — een mysterie voor {day}.",
        "Deze keer geen tag voor {target}: iemands claim werd afgewezen.",
        "De claim dat {target} was getagd, doorstond de controle niet.",
        "Iemand waagde een poging op {target}, maar de tag werd {timeOfDay} afgewezen.",
        "Op {day} werd een tagpoging op {target} afgewezen; de jager blijft onbekend."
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

    private static readonly string[] LeadChangeTemplatesNl =
    [
        "{newLeader} neemt de leiding over van {oldLeader}!",
        "{newLeader} schuift {oldLeader} voorbij op de ranglijst.",
        "{newLeader} passeert {oldLeader} en pakt {timeOfDay} de eerste plek.",
        "De ranglijst schuift: {newLeader} staat nu bovenaan, vóór {oldLeader}.",
        "{newLeader} pakt {day} de koppositie af van {oldLeader}.",
        "Een nieuwe koploper! {newLeader} gaat {oldLeader} voorbij en grijpt de leiding."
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

    private static readonly string[] FirstLeadTemplatesNl =
    [
        "{newLeader} neemt de leiding!",
        "{newLeader} klimt {timeOfDay} naar de eerste plek.",
        "De ranglijst heeft een nieuwe koploper: {newLeader}.",
        "{newLeader} pakt {day} de koppositie.",
        "Een nieuwe koploper! {newLeader} schuift door naar de leiding.",
        "{newLeader} geeft nu het tempo aan, helemaal bovenaan de ranglijst."
    ];

    /// <summary>Creates a randomly selected confirmed-tag story with all slots filled.</summary>
    public static FeedStory CreateTagConfirmed(
        string hunter,
        string target,
        string conditionEnglish,
        string conditionDutch,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        var english = Fill(Pick(TagConfirmedTemplates),
            ("hunter", hunter),
            ("target", target),
            ("condition", conditionEnglish),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
        var dutch = Fill(Pick(TagConfirmedTemplatesNl),
            ("hunter", hunter),
            ("target", target),
            ("condition", conditionDutch),
            ("timeOfDay", GetTimeOfDayNl(createdAt)),
            ("day", GetGameDayNl(gameCreatedAt, createdAt)));
        return new FeedStory(english, dutch);
    }

    /// <summary>Creates a randomly selected denied-tag story that keeps the hunter anonymous.</summary>
    public static FeedStory CreateTagDenied(
        string target,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        var english = Fill(Pick(TagDeniedTemplates),
            ("target", target),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
        var dutch = Fill(Pick(TagDeniedTemplatesNl),
            ("target", target),
            ("timeOfDay", GetTimeOfDayNl(createdAt)),
            ("day", GetGameDayNl(gameCreatedAt, createdAt)));
        return new FeedStory(english, dutch);
    }

    /// <summary>Creates a randomly selected story for a new or replaced game leader.</summary>
    public static FeedStory CreateLeadChange(
        string newLeader,
        string? oldLeader,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(oldLeader))
        {
            var english = Fill(Pick(FirstLeadTemplates),
                ("newLeader", newLeader),
                ("timeOfDay", GetTimeOfDay(createdAt)),
                ("day", GetGameDay(gameCreatedAt, createdAt)));
            var dutch = Fill(Pick(FirstLeadTemplatesNl),
                ("newLeader", newLeader),
                ("timeOfDay", GetTimeOfDayNl(createdAt)),
                ("day", GetGameDayNl(gameCreatedAt, createdAt)));
            return new FeedStory(english, dutch);
        }

        return new FeedStory(
            Fill(Pick(LeadChangeTemplates),
                ("newLeader", newLeader),
                ("oldLeader", oldLeader),
                ("timeOfDay", GetTimeOfDay(createdAt)),
                ("day", GetGameDay(gameCreatedAt, createdAt))),
            Fill(Pick(LeadChangeTemplatesNl),
                ("newLeader", newLeader),
                ("oldLeader", oldLeader),
                ("timeOfDay", GetTimeOfDayNl(createdAt)),
                ("day", GetGameDayNl(gameCreatedAt, createdAt))));
    }

    private static readonly string[] BadgeTemplates =
    [
        "{hunter} earns the {badge} badge: {detail}.",
        "{badge} for {hunter} — {detail}!",
        "{hunter} unlocks {badge}: {detail}."
    ];

    private static readonly string[] BadgeTemplatesNl =
    [
        "{hunter} verdient de badge {badge}: {detail}.",
        "{badge} voor {hunter} — {detail}!",
        "{hunter} ontgrendelt {badge}: {detail}."
    ];

    private static readonly string[] FirstBloodDetails =
    [
        "the very first tag of the game: {hunter} catches {target}",
        "{hunter} opens the score by tagging {target}",
        "the scoreboard opens with {hunter}'s tag on {target}"
    ];

    private static readonly string[] FirstBloodDetailsNl =
    [
        "de allereerste tag van het spel: {hunter} tagt {target}",
        "{hunter} opent de score door {target} te taggen",
        "het scorebord opent met de tag van {hunter} op {target}"
    ];

    private static readonly string[] RevengeDetails =
    [
        "{hunter} repays {target} for an earlier tag",
        "{hunter} gets even with {target}",
        "what {target} started, {hunter} finished"
    ];

    private static readonly string[] RevengeDetailsNl =
    [
        "{hunter} tagt {target} terug voor een eerdere tag",
        "gelijkmaker: {hunter} tagt {target} terug",
        "wat {target} begon, maakt {hunter} af"
    ];

    private static readonly string[] FeudDetails =
    [
        "the feud between {hunter} and {target} keeps growing",
        "{hunter} and {target} keep tagging each other back",
        "nobody backs down: {hunter} tags {target} again"
    ];

    private static readonly string[] FeudDetailsNl =
    [
        "de vete tussen {hunter} en {target} blijft groeien",
        "{hunter} en {target} blijven elkaar terugtaggen",
        "niemand geeft toe: {hunter} tagt {target} alweer"
    ];

    private static readonly string[] VendettaDetails =
    [
        "the vendetta between {hunter} and {target} is in full swing",
        "{hunter} and {target} just will not let it go",
        "the rivalry of {hunter} and {target} reaches a new high"
    ];

    private static readonly string[] VendettaDetailsNl =
    [
        "de vendetta tussen {hunter} en {target} is in volle gang",
        "{hunter} en {target} laten het maar niet los",
        "de rivaliteit tussen {hunter} en {target} bereikt een nieuw hoogtepunt"
    ];

    private static readonly string[] FinalHourDetails =
    [
        "{hunter} tags {target} in the closing stretch of the game",
        "with the clock running out, {hunter} catches {target}",
        "a last-minute strike: {hunter} takes down {target} before the end"
    ];

    private static readonly string[] FinalHourDetailsNl =
    [
        "{hunter} tagt {target} in de slotfase van het spel",
        "terwijl de klok tikt, tagt {hunter} {target}",
        "een treffer op het nippertje: {hunter} haalt {target} neer vlak voor het einde"
    ];

    private static readonly string[] HatTrickDetails =
    [
        "{hunter} completes a hat-trick with a tag on {target}",
        "three in a day! {hunter}'s tag on {target} completes the set",
        "{hunter} makes it a hat-trick by tagging {target}"
    ];

    private static readonly string[] HatTrickDetailsNl =
    [
        "{hunter} maakt een hattrick compleet met een tag op {target}",
        "drie keer op één dag! De tag van {hunter} op {target} maakt de reeks compleet",
        "{hunter} maakt er een hattrick van door {target} te taggen"
    ];

    /// <summary>Creates a randomly selected badge story with all slots filled.</summary>
    public static FeedStory CreateBadgeAwarded(
        BadgeType badge,
        string hunter,
        string target,
        DateTimeOffset gameCreatedAt,
        DateTimeOffset createdAt)
    {
        var english = Fill(Pick(BadgeTemplates),
            ("badge", GetBadgeName(badge)),
            ("detail", Pick(PickEnglishDetails(badge))),
            ("hunter", hunter),
            ("target", target),
            ("timeOfDay", GetTimeOfDay(createdAt)),
            ("day", GetGameDay(gameCreatedAt, createdAt)));
        var dutch = Fill(Pick(BadgeTemplatesNl),
            ("badge", GetBadgeNameNl(badge)),
            ("detail", Pick(PickDutchDetails(badge))),
            ("hunter", hunter),
            ("target", target),
            ("timeOfDay", GetTimeOfDayNl(createdAt)),
            ("day", GetGameDayNl(gameCreatedAt, createdAt)));
        return new FeedStory(english, dutch);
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

    /// <summary>Gets the Dutch display name of a badge.</summary>
    public static string GetBadgeNameNl(BadgeType badge) => badge switch
    {
        BadgeType.FirstBlood => "Eerste Bloed",
        BadgeType.Revenge => "Revanche",
        BadgeType.Feud => "Vete",
        BadgeType.Vendetta => "Vendetta",
        BadgeType.FinalHour => "Laatste Uur",
        _ => "Hattrick"
    };

    private static string[] PickEnglishDetails(BadgeType badge) => badge switch
    {
        BadgeType.FirstBlood => FirstBloodDetails,
        BadgeType.Revenge => RevengeDetails,
        BadgeType.Feud => FeudDetails,
        BadgeType.Vendetta => VendettaDetails,
        BadgeType.FinalHour => FinalHourDetails,
        _ => HatTrickDetails
    };

    private static string[] PickDutchDetails(BadgeType badge) => badge switch
    {
        BadgeType.FirstBlood => FirstBloodDetailsNl,
        BadgeType.Revenge => RevengeDetailsNl,
        BadgeType.Feud => FeudDetailsNl,
        BadgeType.Vendetta => VendettaDetailsNl,
        BadgeType.FinalHour => FinalHourDetailsNl,
        _ => HatTrickDetailsNl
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

    private static string GetTimeOfDayNl(DateTimeOffset createdAt)
    {
        // Use the server's local time rather than UTC so time-of-day flavor
        // matches what players actually experience.
        var hour = createdAt.LocalDateTime.Hour;
        return hour switch
        {
            0 => "rond middernacht",
            >= 1 and < 5 => "in de vroege ochtend",
            >= 5 and < 12 => "in de ochtend",
            12 => "rond het middaguur",
            >= 13 and < 17 => "in de middag",
            >= 17 and < 21 => "in de avond",
            _ => "in de nacht"
        };
    }

    private static string GetGameDay(DateTimeOffset gameCreatedAt, DateTimeOffset createdAt)
    {
        var elapsedDays = (createdAt.UtcDateTime.Date - gameCreatedAt.UtcDateTime.Date).Days;
        var gameDay = Math.Max(1, elapsedDays + 1);
        return $"day {gameDay.ToString(CultureInfo.InvariantCulture)} of the game";
    }

    private static string GetGameDayNl(DateTimeOffset gameCreatedAt, DateTimeOffset createdAt)
    {
        var elapsedDays = (createdAt.UtcDateTime.Date - gameCreatedAt.UtcDateTime.Date).Days;
        var gameDay = Math.Max(1, elapsedDays + 1);
        return $"dag {gameDay.ToString(CultureInfo.InvariantCulture)} van het spel";
    }
}
