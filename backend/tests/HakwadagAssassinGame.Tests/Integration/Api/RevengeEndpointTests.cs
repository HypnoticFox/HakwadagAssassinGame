using System.Net;
using System.Net.Http.Json;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Integration.Api;

/// <summary>Covers the revenge, comeback and badge endpoints from HTTP through the in-memory repositories.</summary>
public sealed class RevengeEndpointTests : ApiTestBase
{
    public RevengeEndpointTests(CustomWebApplicationFactory factory) : base(factory) { }

    private static readonly Guid GameId = Guid.Parse("00000000-0000-0000-0000-000000000a1");
    private static readonly Guid HunterId = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid TaggerId = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid ThirdId = Guid.Parse("00000000-0000-0000-0000-0000000000a4");
    private static readonly Guid FourthId = Guid.Parse("00000000-0000-0000-0000-0000000000a5");

    /// <summary>Seeds an active game with four members and base points of 10 per tag, so two tags behind is 20 points.</summary>
    private async Task<Game> SeedRevengeGameAsync(int basePointsPerTag = 10)
    {
        var creator = await SeedPlayerAsync("creator@test.com", "Creator");
        var game = Game.Create(
            "RevengeGame",
            "REVENGE1",
            DateTimeOffset.UtcNow.AddDays(1),
            10,
            basePointsPerTag,
            confirmationTimeout: TimeSpan.FromMinutes(5),
            assignmentCooldownMinutes: 0,
            id: GameId);
        game.Start();
        await GameRepo.AddAsync(game);

        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, creator.Id, GameRole.Creator));
        foreach (var (id, name) in new[] { (HunterId, "Hunter"), (TaggerId, "Tagger"), (ThirdId, "Third"), (FourthId, "Fourth") })
        {
            await PlayerRepo.AddAsync(Player.Create($"{name.ToLowerInvariant()}@test.com", name, id: id));
            await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, id));
        }

        return game;
    }

    private async Task SetScoreAsync(Guid playerId, int score)
    {
        var membership = (await GamePlayerRepo.GetAsync(GameId, playerId))!;
        membership.AddScore(score);
        await GamePlayerRepo.UpdateAsync(membership);
    }

    /// <summary>Seeds a confirmed tag by the tagger on the hunter.</summary>
    private async Task SeedConfirmedTagAsync(Guid hunterId, Guid targetId, DateTimeOffset resolvedAt)
    {
        var assignment = Assignment.Create(GameId, hunterId, targetId, [AloneCondition.Create()], assignedAt: resolvedAt.AddMinutes(-5));
        assignment.Complete();
        await AssignmentRepo.AddAsync(assignment);
        var submission = TagSubmission.Create(assignment.Id, hunterId, targetId, assignment.Conditions[0].Id, submittedAt: resolvedAt.AddMinutes(-1));
        submission.Confirm(resolvedAt);
        await TagRepo.AddAsync(submission);
    }

    private async Task<string> CreateTokenForAsync(Guid playerId) => await CreateTokenAsync((await PlayerRepo.GetByIdAsync(playerId))!);

    private Task<HttpResponseMessage> PostAsync(string url, Guid playerId) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, url), playerId);

    private Task<HttpResponseMessage> PostJsonAsync(string url, Guid playerId, object body) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body)
        }, playerId);

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, Guid playerId)
    {
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await CreateTokenForAsync(playerId));
        return await Client.SendAsync(request);
    }

    // ── Settings ─────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateGame_WithRevengeSettings_ExposesThemInGameDto()
    {
        var (_, token) = await CreateAuthenticatedPlayerAsync("creator@test.com", "Creator");

        var response = await AuthenticatedPostAsync("/api/games", new CreateGameRequest(
            "Game",
            null,
            null,
            100,
            15,
            null,
            null,
            ComebackThresholdTags: 3,
            ComebackBonusPoints: 75,
            ComebackWindowHours: 6,
            RevengeBonusPoints: 25,
            GrudgeOfferExpiryHours: 12,
            FinalStretchHours: 1), token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var game = await response.Content.ReadFromJsonAsync<GameDto>();
        Assert.NotNull(game);
        Assert.Equal(3, game.ComebackThresholdTags);
        Assert.Equal(75, game.ComebackBonusPoints);
        Assert.Equal(6, game.ComebackWindowHours);
        Assert.Equal(25, game.RevengeBonusPoints);
        Assert.Equal(12, game.GrudgeOfferExpiryHours);
        Assert.Equal(1, game.FinalStretchHours);
    }

    [Fact]
    public async Task CreateGame_WithoutRevengeSettings_UsesDefaults()
    {
        var (_, token) = await CreateAuthenticatedPlayerAsync("creator@test.com", "Creator");

        var response = await AuthenticatedPostAsync("/api/games", new CreateGameRequest("Game", null, null, 100, 15, null, null), token);

        var game = await response.Content.ReadFromJsonAsync<GameDto>();
        Assert.NotNull(game);
        Assert.Equal(2, game.ComebackThresholdTags);
        Assert.Equal(50, game.ComebackBonusPoints);
        Assert.Equal(12, game.ComebackWindowHours);
        Assert.Equal(50, game.RevengeBonusPoints);
        Assert.Equal(24, game.GrudgeOfferExpiryHours);
        Assert.Equal(2, game.FinalStretchHours);
    }

    [Theory]
    [InlineData(0, 50, 12, 50, 24, 2)]
    [InlineData(2, -1, 12, 50, 24, 2)]
    [InlineData(2, 50, 0, 50, 24, 2)]
    [InlineData(2, 50, 12, 50, 24, 0)]
    public async Task CreateGame_WithOutOfRangeRevengeSettings_Returns400(
        int comebackThresholdTags,
        int comebackBonusPoints,
        int comebackWindowHours,
        int revengeBonusPoints,
        int grudgeOfferExpiryHours,
        int finalStretchHours)
    {
        var (_, token) = await CreateAuthenticatedPlayerAsync("creator@test.com", "Creator");

        var response = await AuthenticatedPostAsync("/api/games", new CreateGameRequest(
            "Game", null, null, 100, 15, null, null,
            comebackThresholdTags, comebackBonusPoints, comebackWindowHours, revengeBonusPoints, grudgeOfferExpiryHours, finalStretchHours), token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── Next availability ────────────────────────────────────────────────

    [Fact]
    public async Task GetNextAvailability_PendingOffer_ReturnsOffer()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        var expiresAt = DateTimeOffset.UtcNow.AddHours(20);
        membership.SetGrudgeOffer(new GrudgeOffer([TaggerId], DateTimeOffset.UtcNow, expiresAt));
        await GamePlayerRepo.UpdateAsync(membership);
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/games/{GameId}/assignments/next-availability"), HunterId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var availability = await response.Content.ReadFromJsonAsync<NextAssignmentAvailabilityDto>();
        Assert.NotNull(availability);
        Assert.Equal(expiresAt, availability.GrudgeOffer?.ExpiresAt);
        var candidate = Assert.Single(availability.GrudgeOffer!.Candidates);
        Assert.Equal(TaggerId, candidate.Id);
        Assert.Equal("Tagger", candidate.DisplayName);
        Assert.Null(await AssignmentRepo.GetActiveByHunterIdAsync(GameId, HunterId));
    }

    [Fact]
    public async Task GetNextAvailability_NoOffer_ReturnsNoOffer()
    {
        await SeedRevengeGameAsync();

        var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/games/{GameId}/assignments/next-availability"), HunterId);

        var availability = await response.Content.ReadFromJsonAsync<NextAssignmentAvailabilityDto>();
        Assert.NotNull(availability);
        Assert.Null(availability.GrudgeOffer);
    }

    // ── Claims ───────────────────────────────────────────────────────────

    [Fact]
    public async Task ClaimRevenge_PendingOffer_CreatesRevengeAssignmentOnTagger()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer([TaggerId], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostAsync($"/api/games/{GameId}/assignment/claim-revenge", HunterId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var assignment = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(assignment);
        Assert.True(assignment.IsRevenge);
        Assert.Equal(TaggerId, assignment.Target.Id);
        Assert.Equal("Tagger", assignment.Target.DisplayName);
        Assert.Null((await GamePlayerRepo.GetAsync(GameId, HunterId))!.GrudgeOffer);
        var stored = await AssignmentRepo.GetActiveByHunterIdAsync(GameId, HunterId);
        Assert.NotNull(stored);
        Assert.True(stored.IsRevenge);
        await Factory.MockPushService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<HakwadagAssassinGame.Core.Models.PushTemplate>(template => template.Key == "push.revengeAssignment"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClaimRevenge_ExpiredOffer_Returns400()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer([TaggerId], DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-1)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostAsync($"/api/games/{GameId}/assignment/claim-revenge", HunterId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await AssignmentRepo.GetByGameIdAsync(GameId));
    }

    [Fact]
    public async Task ClaimRevenge_NoOffer_Returns400()
    {
        await SeedRevengeGameAsync();

        var response = await PostAsync($"/api/games/{GameId}/assignment/claim-revenge", HunterId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ClaimRevenge_ByNonMember_Returns401()
    {
        await SeedRevengeGameAsync();
        var (outsider, _) = await CreateAuthenticatedPlayerAsync("outsider@test.com", "Outsider");
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer([TaggerId], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostAsync($"/api/games/{GameId}/assignment/claim-revenge", outsider.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotNull((await GamePlayerRepo.GetAsync(GameId, HunterId))!.GrudgeOffer);
    }

    [Fact]
    public async Task ClaimRevenge_ByAnotherMemberForHunter_Returns400AndKeepsOffer()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer([TaggerId], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostAsync($"/api/games/{GameId}/assignment/claim-revenge", ThirdId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull((await GamePlayerRepo.GetAsync(GameId, HunterId))!.GrudgeOffer);
    }

    [Fact]
    public async Task ClaimRevenge_WithExplicitCandidate_CreatesAssignmentOnThatPlayer()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer(
            [TaggerId, ThirdId], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostJsonAsync(
            $"/api/games/{GameId}/assignment/claim-revenge", HunterId, new { targetPlayerId = ThirdId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var assignment = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(assignment);
        Assert.True(assignment.IsRevenge);
        Assert.Equal(ThirdId, assignment.Target.Id);
        Assert.Equal("Third", assignment.Target.DisplayName);
        Assert.Null((await GamePlayerRepo.GetAsync(GameId, HunterId))!.GrudgeOffer);
        var stored = await AssignmentRepo.GetActiveByHunterIdAsync(GameId, HunterId);
        Assert.NotNull(stored);
        Assert.True(stored.IsRevenge);
        Assert.Equal(ThirdId, stored.TargetId);
    }

    [Fact]
    public async Task ClaimRevenge_WithNonCandidate_Returns400AndKeepsOffer()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer(
            [TaggerId], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostJsonAsync(
            $"/api/games/{GameId}/assignment/claim-revenge", HunterId, new { targetPlayerId = FourthId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull((await GamePlayerRepo.GetAsync(GameId, HunterId))!.GrudgeOffer);
        Assert.Empty(await AssignmentRepo.GetByGameIdAsync(GameId));
    }

    [Fact]
    public async Task ClaimNormal_PendingOffer_CreatesNormalAssignment()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        membership.SetGrudgeOffer(new GrudgeOffer([TaggerId], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await PostAsync($"/api/games/{GameId}/assignment/claim-normal", HunterId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var assignment = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(assignment);
        Assert.False(assignment.IsRevenge);
        Assert.Null((await GamePlayerRepo.GetAsync(GameId, HunterId))!.GrudgeOffer);
        var stored = await AssignmentRepo.GetActiveByHunterIdAsync(GameId, HunterId);
        Assert.NotNull(stored);
        Assert.False(stored.IsRevenge);
        await Factory.MockPushService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<HakwadagAssassinGame.Core.Models.PushTemplate>(template => template.Key == "push.assignment"),
            Arg.Any<CancellationToken>());
    }

    // ── Switch to revenge ────────────────────────────────────────────────

    [Fact]
    public async Task SwitchToRevenge_BehindHunter_RetargetsAssignment()
    {
        await SeedRevengeGameAsync();
        await SetScoreAsync(TaggerId, 40);
        var assignment = Assignment.Create(GameId, HunterId, ThirdId, [AloneCondition.Create()]);
        await AssignmentRepo.AddAsync(assignment);
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await PostAsync($"/api/games/{GameId}/assignment/switch-to-revenge", HunterId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var switched = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(switched);
        Assert.True(switched.IsRevenge);
        Assert.Equal(TaggerId, switched.Target.Id);
        var stored = await AssignmentRepo.GetByIdAsync(assignment.Id);
        Assert.True(stored!.IsRevenge);
        Assert.Equal(TaggerId, stored.TargetId);
        await Factory.MockPushService.Received(1).SendNotificationAsync(
            HunterId,
            Arg.Is<HakwadagAssassinGame.Core.Models.PushTemplate>(template => template.Key == "push.revengeAssignment"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SwitchToRevenge_WithExplicitCandidate_RetargetsToThatPlayer()
    {
        await SeedRevengeGameAsync();
        await SetScoreAsync(TaggerId, 40);
        var assignment = Assignment.Create(GameId, HunterId, ThirdId, [AloneCondition.Create()]);
        await AssignmentRepo.AddAsync(assignment);
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-2));
        await SeedConfirmedTagAsync(FourthId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await PostJsonAsync(
            $"/api/games/{GameId}/assignment/switch-to-revenge", HunterId, new { targetPlayerId = TaggerId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var switched = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(switched);
        Assert.True(switched.IsRevenge);
        Assert.Equal(TaggerId, switched.Target.Id);
        var stored = await AssignmentRepo.GetByIdAsync(assignment.Id);
        Assert.True(stored!.IsRevenge);
        Assert.Equal(TaggerId, stored.TargetId);
    }

    [Fact]
    public async Task SwitchToRevenge_WithNonCandidate_Returns400()
    {
        await SeedRevengeGameAsync();
        await SetScoreAsync(TaggerId, 40);
        var assignment = Assignment.Create(GameId, HunterId, ThirdId, [AloneCondition.Create()]);
        await AssignmentRepo.AddAsync(assignment);
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await PostJsonAsync(
            $"/api/games/{GameId}/assignment/switch-to-revenge", HunterId, new { targetPlayerId = FourthId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await AssignmentRepo.GetByIdAsync(assignment.Id))!.IsRevenge);
        Assert.Equal(ThirdId, (await AssignmentRepo.GetByIdAsync(assignment.Id))!.TargetId);
    }

    [Fact]
    public async Task SwitchToRevenge_SecondTime_Returns400()
    {
        await SeedRevengeGameAsync();
        await SetScoreAsync(TaggerId, 40);
        var assignment = Assignment.Create(GameId, HunterId, ThirdId, [AloneCondition.Create()], isRevenge: true);
        await AssignmentRepo.AddAsync(assignment);
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await PostAsync($"/api/games/{GameId}/assignment/switch-to-revenge", HunterId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ThirdId, (await AssignmentRepo.GetByIdAsync(assignment.Id))!.TargetId);
    }

    [Fact]
    public async Task SwitchToRevenge_NotBehind_Returns400()
    {
        await SeedRevengeGameAsync();
        var assignment = Assignment.Create(GameId, HunterId, ThirdId, [AloneCondition.Create()]);
        await AssignmentRepo.AddAsync(assignment);
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await PostAsync($"/api/games/{GameId}/assignment/switch-to-revenge", HunterId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await AssignmentRepo.GetByIdAsync(assignment.Id))!.IsRevenge);
    }

    [Fact]
    public async Task SwitchToRevenge_WithoutAuthentication_Returns401()
    {
        await SeedRevengeGameAsync();

        var response = await Client.PostAsync($"/api/games/{GameId}/assignment/switch-to-revenge", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMyAssignment_BehindHunter_ExposesSwitchOption()
    {
        await SeedRevengeGameAsync();
        await SetScoreAsync(TaggerId, 40);
        await AssignmentRepo.AddAsync(Assignment.Create(GameId, HunterId, ThirdId, [AloneCondition.Create()]));
        await SeedConfirmedTagAsync(TaggerId, HunterId, DateTimeOffset.UtcNow.AddHours(-1));

        var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/games/{GameId}/assignments/me"), HunterId);

        var assignment = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(assignment);
        Assert.False(assignment.IsRevenge);
        Assert.True(assignment.CanSwitchToRevenge);
        Assert.Equal(TaggerId, assignment.RevengeTarget?.Id);
        Assert.Equal("Tagger", assignment.RevengeTarget?.DisplayName);
    }

    // ── Leaderboard ──────────────────────────────────────────────────────

    [Fact]
    public async Task GetLeaderboard_ExposesBadgesAsEnumNumbers()
    {
        await SeedRevengeGameAsync();
        var membership = (await GamePlayerRepo.GetAsync(GameId, HunterId))!;
        var now = DateTimeOffset.UtcNow;
        membership.AwardBadges([BadgeType.FirstBlood], now.AddHours(-3));
        membership.AwardBadges([BadgeType.HatTrick], now.AddHours(-1));
        await GamePlayerRepo.UpdateAsync(membership);

        var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/games/{GameId}/leaderboard"), HunterId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = await response.Content.ReadFromJsonAsync<List<LeaderboardEntryDto>>();
        var hunter = entries!.Single(entry => entry.Player.Id == HunterId);
        Assert.Equal([BadgeType.HatTrick, BadgeType.FirstBlood], hunter.Badges);
        Assert.Contains("\"badges\":[5,0]", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(entries.Single(entry => entry.Player.Id == TaggerId).Badges);
    }
}
