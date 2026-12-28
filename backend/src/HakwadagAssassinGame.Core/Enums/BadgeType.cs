namespace HakwadagAssassinGame.Core.Enums;

/// <summary>Identifies a badge a player earned during a game.</summary>
public enum BadgeType
{
    /// <summary>The first confirmed tag of the game.</summary>
    FirstBlood,

    /// <summary>The hunter tagged the player who had tagged them before.</summary>
    Revenge,

    /// <summary>The second tag-back between the same pair of players.</summary>
    Feud,

    /// <summary>The third or later tag-back between the same pair of players.</summary>
    Vendetta,

    /// <summary>A tag completed during the final stretch of the game.</summary>
    FinalHour,

    /// <summary>The hunter's third confirmed tag within a rolling 24-hour window.</summary>
    HatTrick
}
