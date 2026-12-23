using HakwadagAssassinGame.Core.Models;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;

namespace HakwadagAssassinGame.Infrastructure.Services;

/// <summary>Adapts the Web Push client library to the application's sender seam.</summary>
public sealed class WebPushSender : IWebPushSender
{
    private readonly PushServiceClient client;

    /// <summary>Initializes the sender with a reusable push-service client.</summary>
    public WebPushSender(PushServiceClient client)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <inheritdoc />
    public async Task SendAsync(
        PushSubscriptionDto subscription,
        string payload,
        PushVapidOptions vapidOptions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(vapidOptions);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        cancellationToken.ThrowIfCancellationRequested();

        var pushSubscription = new PushSubscription
        {
            Endpoint = subscription.Endpoint
        };
        pushSubscription.SetKey(PushEncryptionKeyName.P256DH, subscription.P256dh);
        pushSubscription.SetKey(PushEncryptionKeyName.Auth, subscription.Auth);

        using var authentication = new VapidAuthentication(
            vapidOptions.PublicKey,
            vapidOptions.PrivateKey)
        {
            Subject = vapidOptions.Subject
        };

        try
        {
            await client.RequestPushMessageDeliveryAsync(
                pushSubscription,
                new PushMessage(payload),
                authentication,
                cancellationToken);
        }
        catch (PushServiceClientException exception)
        {
            throw new PushDeliveryException(
                exception.StatusCode,
                "The push service rejected the notification.",
                exception);
        }
    }
}
