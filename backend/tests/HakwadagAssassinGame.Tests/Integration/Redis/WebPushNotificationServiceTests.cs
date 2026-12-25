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

        await service.SendNotificationAsync(playerId, CreateTagConfirmedTemplate("/games/1"));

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

        await service.SendNotificationAsync(playerId, CreateTagConfirmedTemplate());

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

        var template = new PushTemplate(
            "push.tagConfirmed",
            new Dictionary<string, string> { ["source"] = "test" },
            "Tag confirmed",
            "Your tag was confirmed.",
            "/games/game-id/assignment",
            [new ConditionFragment("condition.alone", null)]);
        await service.SendNotificationAsync(playerId, template);

        Assert.NotNull(sender.LastPayload);
        using var json = JsonDocument.Parse(sender.LastPayload);
        Assert.Equal("push.tagConfirmed", json.RootElement.GetProperty("key").GetString());
        Assert.Equal("test", json.RootElement.GetProperty("params").GetProperty("source").GetString());
        Assert.Equal(
            "condition.alone",
            json.RootElement.GetProperty("conditions")[0].GetProperty("key").GetString());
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

        await service.SendNotificationAsync(playerId, CreateTagConfirmedTemplate());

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

    [Fact]
    public async Task RegisterSubscriptionAsync_EndpointRegisteredByAnotherPlayer_MovesOwnershipAndClearsPreviousOwner()
    {
        var previousOwner = Guid.NewGuid();
        var newOwner = Guid.NewGuid();
        const string endpoint = "https://push.example.test/shared";
        var service = CreateService(new RecordingWebPushSender());
        await service.RegisterSubscriptionAsync(
            previousOwner,
            new PushSubscriptionDto(endpoint, "old-p256dh", "old-auth"));

        await service.RegisterSubscriptionAsync(
            newOwner,
            new PushSubscriptionDto(endpoint, "new-p256dh", "new-auth"));

        Assert.Empty(await Database.SetMembersAsync($"push:subscriptions:{previousOwner}"));
        var stored = await Database.SetMembersAsync($"push:subscriptions:{newOwner}");
        Assert.Single(stored);
        using var json = JsonDocument.Parse(stored[0].ToString());
        Assert.Equal(endpoint, json.RootElement.GetProperty("endpoint").GetString());
        Assert.Equal(newOwner.ToString(), await Database.StringGetAsync($"push:endpoint_owner:{endpoint}"));
    }

    [Fact]
    public async Task SendNotificationAsync_EndpointNowOwnedByAnotherPlayer_DoesNotSendToPreviousOwner()
    {
        var previousOwner = Guid.NewGuid();
        var newOwner = Guid.NewGuid();
        const string endpoint = "https://push.example.test/shared";
        var sender = new RecordingWebPushSender();
        var service = CreateService(sender);
        await service.RegisterSubscriptionAsync(
            previousOwner,
            new PushSubscriptionDto(endpoint, "p256dh", "auth"));
        await service.RegisterSubscriptionAsync(
            newOwner,
            new PushSubscriptionDto(endpoint, "p256dh", "auth"));

        await service.SendNotificationAsync(previousOwner, CreateTagConfirmedTemplate());

        Assert.Equal(0, sender.SendCount);
        Assert.Empty(await Database.SetMembersAsync($"push:subscriptions:{previousOwner}"));
    }

    [Fact]
    public async Task SendNotificationAsync_LegacyRowWithoutEndpointOwnerIndex_RemovesRowAndSkipsSend()
    {
        var playerId = Guid.NewGuid();
        var otherPlayerId = Guid.NewGuid();
        const string endpoint = "https://push.example.test/legacy";
        var sender = new RecordingWebPushSender();
        var service = CreateService(sender);
        var serializedSubscription = JsonSerializer.Serialize(
            new PushSubscriptionDto(endpoint, "p256dh", "auth"),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        _ = await Database.SetAddAsync($"push:subscriptions:{playerId}", serializedSubscription);
        _ = await Database.StringSetAsync($"push:endpoint_owner:{endpoint}", otherPlayerId.ToString());

        await service.SendNotificationAsync(playerId, CreateTagConfirmedTemplate());

        Assert.Equal(0, sender.SendCount);
        Assert.Empty(await Database.SetMembersAsync($"push:subscriptions:{playerId}"));
    }

    [Fact]
    public async Task SendNotificationAsync_TwoEndpointsForSamePlayer_SendsToBoth()
    {
        var playerId = Guid.NewGuid();
        var sender = new RecordingWebPushSender();
        var service = CreateService(sender);
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/1", "p256dh-1", "auth-1"));
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto("https://push.example.test/2", "p256dh-2", "auth-2"));

        await service.SendNotificationAsync(playerId, CreateTagConfirmedTemplate());

        Assert.Equal(2, (await Database.SetMembersAsync($"push:subscriptions:{playerId}")).Length);
        Assert.Equal(2, sender.SendCount);
    }

    [Fact]
    public async Task UnsubscribeAsync_MatchingEndpoint_RemovesEndpointOwnerIndex()
    {
        var playerId = Guid.NewGuid();
        const string endpoint = "https://push.example.test/1";
        var service = CreateService(new RecordingWebPushSender());
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto(endpoint, "p256dh", "auth"));

        await service.UnsubscribeAsync(playerId, endpoint);

        Assert.False(await Database.KeyExistsAsync($"push:endpoint_owner:{endpoint}"));
    }

    [Fact]
    public async Task UnsubscribeAsync_EndpointOwnedByAnotherPlayer_KeepsEndpointOwnerIndex()
    {
        var previousOwner = Guid.NewGuid();
        var newOwner = Guid.NewGuid();
        const string endpoint = "https://push.example.test/shared";
        var service = CreateService(new RecordingWebPushSender());
        await service.RegisterSubscriptionAsync(
            previousOwner,
            new PushSubscriptionDto(endpoint, "old-p256dh", "old-auth"));
        await service.RegisterSubscriptionAsync(
            newOwner,
            new PushSubscriptionDto(endpoint, "new-p256dh", "new-auth"));

        await service.UnsubscribeAsync(previousOwner, endpoint);

        Assert.Equal(newOwner.ToString(), await Database.StringGetAsync($"push:endpoint_owner:{endpoint}"));
        Assert.Single(await Database.SetMembersAsync($"push:subscriptions:{newOwner}"));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task SendNotificationAsync_StaleSubscription_RemovesEndpointOwnerIndex(HttpStatusCode statusCode)
    {
        var playerId = Guid.NewGuid();
        const string endpoint = "https://push.example.test/1";
        var sender = new RecordingWebPushSender
        {
            ExceptionToThrow = new PushDeliveryException(statusCode, "Subscription is gone.")
        };
        var service = CreateService(sender);
        await service.RegisterSubscriptionAsync(
            playerId,
            new PushSubscriptionDto(endpoint, "p256dh", "auth"));

        await service.SendNotificationAsync(playerId, CreateTagConfirmedTemplate());

        Assert.False(await Database.KeyExistsAsync($"push:endpoint_owner:{endpoint}"));
    }

    private WebPushNotificationService CreateService(
        IWebPushSender sender,
        PushVapidOptions? options = null) =>
        new(
            Multiplexer,
            sender,
            Options.Create(options ?? ConfiguredVapidOptions),
            NullLogger<WebPushNotificationService>.Instance);

    private static PushTemplate CreateTagConfirmedTemplate(string? url = null) =>
        new(
            "push.tagConfirmed",
            null,
            "Tag confirmed",
            "Your tag was confirmed.",
            url);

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
