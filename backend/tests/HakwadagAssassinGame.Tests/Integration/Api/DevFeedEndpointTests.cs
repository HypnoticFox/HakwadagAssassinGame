using System.Net;
using System.Net.Http.Json;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Integration.Api;

public sealed class DevFeedEndpointTests : ApiTestBase
{
    public DevFeedEndpointTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task SeedFeed_AppendsRequestedEntriesWithCursorPaginationAndReturnsSeededCount()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var game = await SeedGameAsync(creator: alice);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        var token = await CreateTokenAsync(alice);

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/feed/seed",
            new { count = 20 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SeedFeedResponse>();
        Assert.NotNull(body);
        Assert.Equal(20, body.SeededCount);

        var firstResponse = await AuthenticatedGetAsync(
            $"/api/games/{game.Id}/feed?limit=10",
            token);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var firstPage = await firstResponse.Content.ReadFromJsonAsync<FeedPageDto>();
        Assert.NotNull(firstPage);
        Assert.True(firstPage.HasMore);
        Assert.Equal(10, firstPage.Entries.Count);

        var lastOfFirstPage = firstPage.Entries[^1];
        var secondResponse = await AuthenticatedGetAsync(
            $"/api/games/{game.Id}/feed?limit=10&before={Uri.EscapeDataString(lastOfFirstPage.Id)}",
            token);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondPage = await secondResponse.Content.ReadFromJsonAsync<FeedPageDto>();
        Assert.NotNull(secondPage);
        Assert.False(secondPage.HasMore);
        Assert.Equal(10, secondPage.Entries.Count);

        var allEntries = firstPage.Entries.Concat(secondPage.Entries).ToArray();
        Assert.Equal(20, allEntries.Select(entry => entry.Id).Distinct().Count());
        Assert.All(allEntries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Text));
            Assert.True(
                entry.Text.Contains("Alice", StringComparison.Ordinal)
                || entry.Text.Contains("Bob", StringComparison.Ordinal));
        });

        var stored = await FeedRepo.GetPageAsync(game.Id, null, 100);
        Assert.Equal(14, stored.Count(entry => entry.Type == FeedEventType.TagConfirmed));
        Assert.Equal(4, stored.Count(entry => entry.Type == FeedEventType.TagDenied));
        Assert.Equal(2, stored.Count(entry => entry.Type == FeedEventType.LeadChange));
        Assert.Equal(
            stored.OrderByDescending(entry => entry.Id, StringComparer.Ordinal).Select(entry => entry.Id),
            stored.Select(entry => entry.Id));
        Assert.Equal(
            stored.OrderByDescending(entry => entry.CreatedAt).Select(entry => entry.CreatedAt),
            stored.Select(entry => entry.CreatedAt));
    }

    [Fact]
    public async Task SeedFeed_OmitsCountToUseFiftyEntryDefault()
    {
        var game = await SeedGameAsync();

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/feed/seed",
            new { });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SeedFeedResponse>();
        Assert.NotNull(body);
        Assert.Equal(50, body.SeededCount);

        var stored = await FeedRepo.GetPageAsync(game.Id, null, 100);
        Assert.Equal(50, stored.Count);
    }

    [Fact]
    public async Task SeedFeed_CapsCountAtTwoHundred()
    {
        var game = await SeedGameAsync();

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/feed/seed",
            new { count = 500 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SeedFeedResponse>();
        Assert.NotNull(body);
        Assert.Equal(200, body.SeededCount);

        var stored = await FeedRepo.GetPageAsync(game.Id, null, 200);
        Assert.Equal(200, stored.Count);
        Assert.Equal(
            stored.OrderByDescending(entry => entry.CreatedAt).Select(entry => entry.CreatedAt),
            stored.Select(entry => entry.CreatedAt));
    }

    [Fact]
    public async Task SeedFeed_UnknownGameReturnsNotFound()
    {
        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{Guid.NewGuid()}/feed/seed",
            new { count = 5 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed record SeedFeedResponse(int SeededCount);
}
