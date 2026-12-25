using System.Net;
using System.Text.Json;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HakwadagAssassinGame.Infrastructure.Services;

/// <summary>Stores Web Push subscriptions and delivers notifications to them.</summary>
public sealed class WebPushNotificationService : IPushNotificationService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDatabase database;
    private readonly IWebPushSender sender;
    private readonly PushVapidOptions vapidOptions;
    private readonly ILogger<WebPushNotificationService> logger;

    /// <summary>Initializes the Web Push notification service.</summary>
    public WebPushNotificationService(
        IConnectionMultiplexer connectionMultiplexer,
        IWebPushSender sender,
        IOptions<PushVapidOptions> vapidOptions,
        ILogger<WebPushNotificationService> logger)
    {
        ArgumentNullException.ThrowIfNull(connectionMultiplexer);
        this.sender = sender ?? throw new ArgumentNullException(nameof(sender));
        this.vapidOptions = vapidOptions?.Value
            ?? throw new ArgumentNullException(nameof(vapidOptions));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        database = connectionMultiplexer.GetDatabase();
    }

    /// <inheritdoc />
    public async Task SendNotificationAsync(
        Guid playerId,
        PushTemplate template,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(template.Key);
        ArgumentException.ThrowIfNullOrWhiteSpace(template.FallbackTitle);
        ArgumentException.ThrowIfNullOrWhiteSpace(template.FallbackBody);
        cancellationToken.ThrowIfCancellationRequested();

        if (!vapidOptions.IsConfigured)
        {
            logger.LogWarning(
                "Skipping Web Push delivery for player {PlayerId}: Push:Vapid is not fully configured.",
                playerId);
            return;
        }

        var setKey = SubscriptionKey(playerId);
        try
        {
            var storedSubscriptions = await database.SetMembersAsync(setKey)
                .WaitAsync(cancellationToken);
            if (storedSubscriptions.Length == 0)
            {
                return;
            }

            var payload = JsonSerializer.Serialize(
                new PushPayload(
                    template.Key,
                    template.Params ?? new Dictionary<string, string>(),
                    template.Conditions,
                    template.FallbackTitle,
                    template.FallbackBody,
                    template.Url),
                JsonOptions);

            foreach (var storedSubscription in storedSubscriptions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryDeserializeSubscription(storedSubscription, out var subscription))
                {
                    logger.LogWarning(
                        "Removing an invalid Web Push subscription for player {PlayerId}.",
                        playerId);
                    await database.SetRemoveAsync(setKey, storedSubscription)
                        .WaitAsync(cancellationToken);
                    continue;
                }

                if (await IsEndpointOwnedByAnotherPlayerAsync(
                        subscription.Endpoint,
                        playerId,
                        cancellationToken))
                {
                    await database.SetRemoveAsync(setKey, storedSubscription)
                        .WaitAsync(cancellationToken);
                    logger.LogInformation(
                        "Removed a duplicated Web Push subscription for player {PlayerId}.",
                        playerId);
                    continue;
                }

                try
                {
                    await sender.SendAsync(
                        subscription,
                        payload,
                        vapidOptions,
                        cancellationToken);
                }
                catch (PushDeliveryException exception)
                    when (exception.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    await database.SetRemoveAsync(setKey, storedSubscription)
                        .WaitAsync(cancellationToken);
                    await ReleaseEndpointOwnerAsync(
                        subscription.Endpoint,
                        playerId,
                        cancellationToken);
                    logger.LogInformation(
                        "Removed a stale Web Push subscription for player {PlayerId}.",
                        playerId);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        exception,
                        "Web Push delivery failed for player {PlayerId}.",
                        playerId);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Web Push notifications could not be delivered for player {PlayerId}.",
                playerId);
        }
    }

    /// <inheritdoc />
    public async Task RegisterSubscriptionAsync(
        Guid playerId,
        PushSubscriptionDto subscription,
        CancellationToken cancellationToken = default)
    {
        ValidateSubscription(subscription);
        cancellationToken.ThrowIfCancellationRequested();

        var setKey = SubscriptionKey(playerId);
        var previousOwnerId = await GetEndpointOwnerAsync(subscription.Endpoint, cancellationToken);
        if (previousOwnerId is not null && previousOwnerId != playerId)
        {
            await RemoveEndpointRowsAsync(previousOwnerId.Value, subscription.Endpoint, cancellationToken);
        }

        await database.StringSetAsync(EndpointOwnerKey(subscription.Endpoint), playerId.ToString())
            .WaitAsync(cancellationToken);

        var storedSubscriptions = await database.SetMembersAsync(setKey)
            .WaitAsync(cancellationToken);

        foreach (var storedSubscription in storedSubscriptions)
        {
            if (TryDeserializeSubscription(storedSubscription, out var existing)
                && string.Equals(existing.Endpoint, subscription.Endpoint, StringComparison.Ordinal))
            {
                await database.SetRemoveAsync(setKey, storedSubscription)
                    .WaitAsync(cancellationToken);
            }
        }

        var serializedSubscription = JsonSerializer.Serialize(subscription, JsonOptions);
        await database.SetAddAsync(setKey, serializedSubscription)
            .WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task UnsubscribeAsync(
        Guid playerId,
        string endpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        cancellationToken.ThrowIfCancellationRequested();

        var setKey = SubscriptionKey(playerId);
        var storedSubscriptions = await database.SetMembersAsync(setKey)
            .WaitAsync(cancellationToken);

        foreach (var storedSubscription in storedSubscriptions)
        {
            if (TryDeserializeSubscription(storedSubscription, out var existing)
                && string.Equals(existing.Endpoint, endpoint, StringComparison.Ordinal))
            {
                await database.SetRemoveAsync(setKey, storedSubscription)
                    .WaitAsync(cancellationToken);
            }
        }

        await ReleaseEndpointOwnerAsync(endpoint, playerId, cancellationToken);
    }

    private static string SubscriptionKey(Guid playerId) => $"push:subscriptions:{playerId}";

    private static string EndpointOwnerKey(string endpoint) => $"push:endpoint_owner:{endpoint}";

    private async Task<Guid?> GetEndpointOwnerAsync(
        string endpoint,
        CancellationToken cancellationToken)
    {
        var ownerValue = await database.StringGetAsync(EndpointOwnerKey(endpoint))
            .WaitAsync(cancellationToken);
        if (ownerValue.HasValue
            && Guid.TryParse(ownerValue.ToString(), out var ownerId))
        {
            return ownerId;
        }

        return null;
    }

    private async Task<bool> IsEndpointOwnedByAnotherPlayerAsync(
        string endpoint,
        Guid playerId,
        CancellationToken cancellationToken)
    {
        var ownerId = await GetEndpointOwnerAsync(endpoint, cancellationToken);
        return ownerId is not null && ownerId != playerId;
    }

    private async Task RemoveEndpointRowsAsync(
        Guid playerId,
        string endpoint,
        CancellationToken cancellationToken)
    {
        var setKey = SubscriptionKey(playerId);
        var storedSubscriptions = await database.SetMembersAsync(setKey)
            .WaitAsync(cancellationToken);
        foreach (var storedSubscription in storedSubscriptions)
        {
            if (TryDeserializeSubscription(storedSubscription, out var existing)
                && string.Equals(existing.Endpoint, endpoint, StringComparison.Ordinal))
            {
                await database.SetRemoveAsync(setKey, storedSubscription)
                    .WaitAsync(cancellationToken);
            }
        }
    }

    private async Task ReleaseEndpointOwnerAsync(
        string endpoint,
        Guid playerId,
        CancellationToken cancellationToken)
    {
        var ownerId = await GetEndpointOwnerAsync(endpoint, cancellationToken);
        if (ownerId == playerId)
        {
            await database.KeyDeleteAsync(EndpointOwnerKey(endpoint))
                .WaitAsync(cancellationToken);
        }
    }

    private static void ValidateSubscription(PushSubscriptionDto subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscription.Endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscription.P256dh);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscription.Auth);
    }

    private static bool TryDeserializeSubscription(
        RedisValue storedSubscription,
        out PushSubscriptionDto subscription)
    {
        try
        {
            var deserialized = JsonSerializer.Deserialize<PushSubscriptionDto>(
                storedSubscription.ToString(),
                JsonOptions);
            if (deserialized is not null
                && !string.IsNullOrWhiteSpace(deserialized.Endpoint)
                && !string.IsNullOrWhiteSpace(deserialized.P256dh)
                && !string.IsNullOrWhiteSpace(deserialized.Auth))
            {
                subscription = deserialized;
                return true;
            }
        }
        catch (JsonException)
        {
            // Corrupt entries are treated like invalid subscriptions and removed by the caller.
        }

        subscription = null!;
        return false;
    }

    private sealed record PushPayload(
        string Key,
        IReadOnlyDictionary<string, string> Params,
        IReadOnlyList<ConditionFragment>? Conditions,
        string Title,
        string Body,
        string? Url);
}
