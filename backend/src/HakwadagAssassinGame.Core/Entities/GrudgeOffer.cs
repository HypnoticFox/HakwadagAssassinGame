using System.Text.Json.Serialization;

namespace HakwadagAssassinGame.Core.Entities;

/// <summary>
/// A pending invitation for a player to take revenge on one of the players who currently owe them a
/// tag-back. The player claims it (on a chosen candidate, or the most recent by default) before
/// <see cref="ExpiresAt"/>; afterwards a normal assignment is created instead.
/// </summary>
public sealed record GrudgeOffer
{
    /// <summary>
    /// Initializes an offer from a candidate list. Accepts a legacy single <paramref name="taggerPlayerId"/>
    /// so offers persisted before candidates were introduced deserialize into a one-candidate offer.
    /// </summary>
    [JsonConstructor]
    public GrudgeOffer(
        DateTimeOffset offeredAt,
        DateTimeOffset expiresAt,
        List<Guid>? candidatePlayerIds = null,
        Guid? taggerPlayerId = null)
    {
        CandidatePlayerIds = candidatePlayerIds is { Count: > 0 }
            ? candidatePlayerIds
            : taggerPlayerId is Guid legacyId ? [legacyId] : [];
        TaggerPlayerId = taggerPlayerId;
        OfferedAt = offeredAt;
        ExpiresAt = expiresAt;
    }

    /// <summary>Creates an offer from an ordered candidate list, most recent tagger first.</summary>
    public GrudgeOffer(List<Guid> candidatePlayerIds, DateTimeOffset offeredAt, DateTimeOffset expiresAt)
        : this(offeredAt, expiresAt, candidatePlayerIds, null)
    {
    }

    /// <summary>Gets the players the hunter may take revenge on, most recent tagger first.</summary>
    public List<Guid> CandidatePlayerIds { get; init; }

    /// <summary>Gets the legacy single tagger when the offer predates candidate lists; otherwise null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? TaggerPlayerId { get; }

    /// <summary>Gets when the offer was opened.</summary>
    public DateTimeOffset OfferedAt { get; init; }

    /// <summary>Gets when the offer expires; a normal assignment is created afterwards.</summary>
    public DateTimeOffset ExpiresAt { get; init; }
}
