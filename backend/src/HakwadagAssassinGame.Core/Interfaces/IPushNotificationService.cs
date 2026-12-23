using HakwadagAssassinGame.Core.Models;

namespace HakwadagAssassinGame.Core.Interfaces;

/// <summary>Delivers push notifications to players.</summary>
public interface IPushNotificationService
{
    /// <summary>Sends a notification to a player.</summary>
    Task SendNotificationAsync(
        Guid playerId,
        string title,
        string message,
        string? url = null,
        CancellationToken cancellationToken = default);

    /// <summary>Preserves calls that pass a cancellation token as the fourth argument.</summary>
    Task SendNotificationAsync(
        Guid playerId,
        string title,
        string message,
        CancellationToken cancellationToken) =>
        SendNotificationAsync(playerId, title, message, null, cancellationToken);

    /// <summary>Registers or replaces a player's Web Push subscription.</summary>
    Task RegisterSubscriptionAsync(
        Guid playerId,
        PushSubscriptionDto subscription,
        CancellationToken cancellationToken = default);

    /// <summary>Removes a player's Web Push subscription by endpoint.</summary>
    Task UnsubscribeAsync(
        Guid playerId,
        string endpoint,
        CancellationToken cancellationToken = default);
}
