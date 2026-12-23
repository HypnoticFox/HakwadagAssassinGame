namespace HakwadagAssassinGame.Infrastructure.Services;

/// <summary>VAPID application-server settings for Web Push.</summary>
public sealed class PushVapidOptions
{
    /// <summary>The configuration section containing the VAPID settings.</summary>
    public const string SectionName = "Push:Vapid";

    /// <summary>Contact information for the application server.</summary>
    public string Subject { get; set; } = "mailto:noreply@jarnovos.com";

    /// <summary>The public VAPID key shared with browser subscriptions.</summary>
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>The private VAPID key used to authenticate push requests.</summary>
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>Gets whether all required VAPID settings are present.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Subject)
        && !string.IsNullOrWhiteSpace(PublicKey)
        && !string.IsNullOrWhiteSpace(PrivateKey);
}
