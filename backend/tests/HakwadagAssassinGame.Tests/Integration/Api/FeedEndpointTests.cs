using System.Net;
using System.Net.Http.Json;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Integration.Api;

public sealed class FeedEndpointTests : ApiTestBase
{
    public FeedEndpointTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task GetFeed_ReturnsNewestFirstPageAndSupportsBeforeCursor()
    {
        var (member, token) = await CreateAuthenticatedPlayerAsync();
        var game = await SeedGameAsync(creator: member);
        var createdAt = DateTimeOffset.UtcNow;
        var older = CreateEntry(game.Id, "0001-a", "older", createdAt);
        var newer = CreateEntry(game.Id, "0002-a", "newer", createdAt.AddMinutes(1));
        var newest = CreateEntry(game.Id, "0003-a", "newest", createdAt.AddMinutes(2));
        await FeedRepo.AppendAsync(older);
        await FeedRepo.AppendAsync(newer);
        await FeedRepo.AppendAsync(newest);

        var firstResponse = await AuthenticatedGetAsync(
            $"/api/games/{game.Id}/feed?limit=2",
            token);

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var firstPage = await firstResponse.Content.ReadFromJsonAsync<FeedPageDto>();
        Assert.NotNull(firstPage);
        Assert.True(firstPage.HasMore);
        Assert.Equal([newest.Id, newer.Id], firstPage.Entries.Select(entry => entry.Id));

        var secondResponse = await AuthenticatedGetAsync(
            $"/api/games/{game.Id}/feed?before={Uri.EscapeDataString(newer.Id)}&limit=2",
            token);

        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondPage = await secondResponse.Content.ReadFromJsonAsync<FeedPageDto>();
        Assert.NotNull(secondPage);
        Assert.False(secondPage.HasMore);
        Assert.Equal([older.Id], secondPage.Entries.Select(entry => entry.Id));
    }

    [Fact]
    public async Task GetFeed_NonMemberReturnsForbidden()
    {
        var (_, token) = await CreateAuthenticatedPlayerAsync();
        var game = await SeedGameAsync();

        var response = await AuthenticatedGetAsync($"/api/games/{game.Id}/feed", token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static FeedEntry CreateEntry(
        Guid gameId,
        string id,
        string text,
        DateTimeOffset createdAt) =>
        new(id, gameId, FeedEventType.TagConfirmed, text, createdAt, Guid.NewGuid(), Guid.NewGuid());
}
