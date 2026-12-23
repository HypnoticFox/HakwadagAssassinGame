namespace HakwadagAssassinGame.Core.Models;

/// <summary>Contains the endpoint and encryption keys for a Web Push subscription.</summary>
public sealed record PushSubscriptionDto(string Endpoint, string P256dh, string Auth);
