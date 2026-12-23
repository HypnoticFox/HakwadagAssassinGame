using System.Net;
using System.Net.Http.Json;
using HakwadagAssassinGame.Core.Models;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Integration.Api;

public sealed class PushEndpointTests(CustomWebApplicationFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task GetVapidPublicKey_WhenConfigured_ReturnsPublicKey()
    {
        var response = await Client.GetAsync("/api/push/vapid-public-key");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<VapidPublicKeyResponse>();
        Assert.NotNull(body);
        Assert.Equal("test-public-key", body.PublicKey);
    }

    [Fact]
    public async Task Subscribe_AuthenticatedPlayer_RegistersTheirSubscription()
    {
        var (player, token) = await CreateAuthenticatedPlayerAsync();
        var subscription = new PushSubscriptionDto(
            "https://push.example.test/subscription/1",
            "test-p256dh",
            "test-auth");

        var response = await AuthenticatedPostAsync(
            "/api/push/subscribe",
            subscription,
            token);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await Factory.MockPushService.Received(1).RegisterSubscriptionAsync(
            player.Id,
            Arg.Is<PushSubscriptionDto>(value => value == subscription),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unsubscribe_AuthenticatedPlayer_RemovesTheirEndpoint()
    {
        var (player, token) = await CreateAuthenticatedPlayerAsync();
        const string endpoint = "https://push.example.test/subscription/1";

        var response = await AuthenticatedDeleteAsync(
            $"/api/push/subscribe?endpoint={Uri.EscapeDataString(endpoint)}",
            token);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await Factory.MockPushService.Received(1).UnsubscribeAsync(
            player.Id,
            endpoint,
            Arg.Any<CancellationToken>());
    }

    private sealed record VapidPublicKeyResponse(string PublicKey);
}
