using HakwadagAssassinGame.Core.Models;

namespace HakwadagAssassinGame.Infrastructure.Services;

/// <summary>Sends an encrypted Web Push payload to one browser subscription.</summary>
public interface IWebPushSender
{
    /// <summary>Sends a payload using the supplied VAPID settings.</summary>
    Task SendAsync(
        PushSubscriptionDto subscription,
        string payload,
        PushVapidOptions vapidOptions,
        CancellationToken cancellationToken = default);
}
