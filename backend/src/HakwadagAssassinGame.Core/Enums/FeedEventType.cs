namespace HakwadagAssassinGame.Core.Enums;

/// <summary>Identifies a story recorded in a game's activity feed.</summary>
public enum FeedEventType
{
    /// <summary>A tag was confirmed.</summary>
    TagConfirmed,

    /// <summary>A tag attempt was denied.</summary>
    TagDenied,

    /// <summary>The player in the lead changed.</summary>
    LeadChange,

    /// <summary>A player earned a badge.</summary>
    BadgeAwarded
}
