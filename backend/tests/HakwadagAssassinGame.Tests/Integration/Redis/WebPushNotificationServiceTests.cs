using System.Net;
using System.Text.Json;
using HakwadagAssassinGame.Core.Models;
using HakwadagAssassinGame.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HakwadagAssassinGame.Tests.Integration.Redis;

public sealed class WebPushNotificationServiceTests : RedisTestBase
{
    private static readonly PushVapidOptions ConfiguredVapidOptions = new()
    {
        Subject = "mailto:test@example.com",
        PublicKey = "test-public-key",
        PrivateKey = "test-private-key"
    };

    [Fact]
    public async Task RegisterSubscriptionAsync_SameEndpoint_ReplacesExistingKeys()
    {
        var playerId = Guid.NewGuid();
        var sender = new RecordingWebPushSender();
        var service = CreateService(sender);

        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "old-p256dh", "old-auth"));
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "new-p256dh", "new-auth"));

        var stored = await Database.SetMembersAsync($"push:subscriptions:{playerId}");

        Assert.Single(stored);
        using var json = JsonDocument.Parse(stored[0].ToString());
        Assert.Equal("https://push.example.test/1", json.RootElement.GetProperty("endpoint").GetString());
        Assert.Equal("new-p256dh", json.RootElement.GetProperty("p256dh").GetString());
        Assert.Equal("new-auth", json.RootElement.GetProperty("auth").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task SendNotificationAsync_StaleSubscription_RemovesIt(HttpStatusCode statusCode)
    {
        var playerId = Guid.NewGuid();
        var sender = new RecordingWebPushSender
        {
            ExceptionToThrow = new PushDeliveryException(statusCode, "Subscription is gone.")
        };
        var service = CreateService(sender);
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "p256dh", "auth"));

        await service.SendNotificationAsync(playerId, "Tag confirmed", "Your tag was confirmed.", "/games/1");

        Assert.Empty(await Database.SetMembersAsync($"push:subscriptions:{playerId}"));
    }

    [Fact]
    public async Task SendNotificationAsync_UnconfiguredVapid_DoesNotSendOrRemoveSubscriptions()
    {
        var playerId = Guid.NewGuid();
        var sender = new RecordingWebPushSender();
        var service = CreateService(sender, new PushVapidOptions());
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "p256dh", "auth"));

        await service.SendNotificationAsync(playerId, "Tag confirmed", "Your tag was confirmed.");

        Assert.Equal(0, sender.SendCount);
        Assert.Single(await Database.SetMembersAsync($"push:subscriptions:{playerId}"));
    }

    [Fact]
    public async Task SendNotificationAsync_SerializesServiceWorkerPayload()
    {
        var playerId = Guid.NewGuid();
        var sender = new RecordingWebPushSender();
        var service = CreateService(sender);
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "p256dh", "auth"));

        await service.SendNotificationAsync(
            playerId,
            "Tag confirmed",
            "Your tag was confirmed.",
            "/games/game-id/assignment");

        Assert.NotNull(sender.LastPayload);
        using var json = JsonDocument.Parse(sender.LastPayload);
        Assert.Equal("Tag confirmed", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("Your tag was confirmed.", json.RootElement.GetProperty("body").GetString());
        Assert.Equal("/games/game-id/assignment", json.RootElement.GetProperty("url").GetString());
    }

    [Fact]
    public async Task SendNotificationAsync_NonStaleFailure_DoesNotThrowOrRemoveSubscription()
    {
        var playerId = Guid.NewGuid();
        var sender = new RecordingWebPushSender
        {
            ExceptionToThrow = new InvalidOperationException("Temporary push service failure.")
        };
        var service = CreateService(sender);
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "p256dh", "auth"));

        await service.SendNotificationAsync(playerId, "Tag confirmed", "Your tag was confirmed.");

        Assert.Equal(1, sender.SendCount);
        Assert.Single(await Database.SetMembersAsync($"push:subscriptions:{playerId}"));
    }

    [Fact]
    public async Task UnsubscribeAsync_Endpoint_RemovesMatchingSubscription()
    {
        var playerId = Guid.NewGuid();
        var service = CreateService(new RecordingWebPushSender());
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "p256dh", "auth"));

        await service.UnsubscribeAsync(playerId, "https://push.example.test/1");

        Assert.Empty(await Database.SetMembersAsync($"push:subscriptions:{playerId}"));
    }

    private WebPushNotificationService CreateService(
        IWebPushSender sender,
        PushVapidOptions? options = null) =>
        new(
            Multiplexer,
            sender,
            Options.Create(options ?? ConfiguredVapidOptions),
            NullLogger<WebPushNotificationService>.Instance);

    private sealed class RecordingWebPushSender : IWebPushSender
    {
        public int SendCount { get; private set; }

        public Exception? ExceptionToThrow { get; init; }

        public string? LastPayload { get; private set; }

        public Task SendAsync(
            PushSubscriptionDto subscription,
            string payload,
            PushVapidOptions vapidOptions,
            CancellationToken cancellationToken = default)
        {
            SendCount++;
            LastPayload = payload;
            if (ExceptionToThrow is not null)
            {
                return Task.FromException(ExceptionToThrow);
            }

            return Task.CompletedTask;
        }
    }
}
