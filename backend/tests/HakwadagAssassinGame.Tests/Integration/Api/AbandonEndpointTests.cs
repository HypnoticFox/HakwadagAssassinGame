using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Integration.Api;

/// <summary>Covers the assignment-abandon endpoint from HTTP through the in-memory repositories.</summary>
public sealed class AbandonEndpointTests : ApiTestBase
{
    public AbandonEndpointTests(CustomWebApplicationFactory factory) : base(factory) { }

    private static readonly Guid GameId = Guid.Parse("00000000-0000-0000-0000-000000000b1");
    private static readonly Guid HunterId = Guid.Parse("00000000-0000-0000-0000-000000000b2");
    private static readonly Guid TargetId = Guid.Parse("00000000-0000-0000-0000-000000000b3");
    private static readonly Guid ThirdId = Guid.Parse("00000000-0000-0000-0000-000000000b4");

    private async Task SeedActiveGameAsync(int assignmentCooldownMinutes = 30)
    {
        var game = Game.Create(
            "AbandonGame",
            "ABANDON1",
            DateTimeOffset.UtcNow.AddDays(1),
            10,
            10,
            confirmationTimeout: TimeSpan.FromMinutes(5),
            assignmentCooldownMinutes: assignmentCooldownMinutes,
            id: GameId,
            createdAt: DateTimeOffset.UtcNow.AddHours(-13));
        game.Start();
        await GameRepo.AddAsync(game);

        foreach (var (id, name) in new[] { (HunterId, "Hunter"), (TargetId, "Target"), (ThirdId, "Third") })
        {
            await PlayerRepo.AddAsync(Player.Create($"{name.ToLowerInvariant()}@test.com", name, id: id));
            await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, id));
        }
    }

    private async Task<string> TokenForAsync(Guid playerId) =>
        await CreateTokenAsync((await PlayerRepo.GetByIdAsync(playerId))!);

    private async Task<HttpResponseMessage> PostAsync(Guid playerId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/games/{GameId}/assignment/abandon");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenForAsync(playerId));
        return await Client.SendAsync(request);
    }

    [Fact]
    public async Task Abandon_WithoutAuthentication_Returns401()
    {
        await SeedActiveGameAsync();

        var response = await Client.PostAsync($"/api/games/{GameId}/assignment/abandon", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Abandon_ByNonMember_Returns401()
    {
        await SeedActiveGameAsync();
        var (outsider, token) = await CreateAuthenticatedPlayerAsync("outsider@test.com", "Outsider");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/games/{GameId}/assignment/abandon");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Abandon_HappyPath_AbandonsAssignmentAndMarksMembership()
    {
        await SeedActiveGameAsync();
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]);
        await AssignmentRepo.AddAsync(assignment);

        var response = await PostAsync(HunterId);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(AssignmentStatus.Abandoned, (await AssignmentRepo.GetByIdAsync(assignment.Id))!.Status);
        Assert.NotNull((await GamePlayerRepo.GetAsync(GameId, HunterId))!.LastAbandonedAt);
        await Factory.MockPushService.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Any<HakwadagAssassinGame.Core.Models.PushTemplate>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Abandon_NoActiveAssignment_Returns404()
    {
        await SeedActiveGameAsync();

        var response = await PostAsync(HunterId);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Abandon_WithPendingOutgoingTag_Returns400()
    {
        await SeedActiveGameAsync();
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()]);
        await AssignmentRepo.AddAsync(assignment);
        var submission = TagSubmission.Create(assignment.Id, HunterId, TargetId, assignment.Conditions[0].Id);
        await TagRepo.AddAsync(submission);

        var response = await PostAsync(HunterId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(AssignmentStatus.Active, (await AssignmentRepo.GetByIdAsync(assignment.Id))!.Status);
    }

    [Fact]
    public async Task GetNextAvailability_AfterAbandon_ShowsCooldown()
    {
        await SeedActiveGameAsync(assignmentCooldownMinutes: 30);
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()],
            assignedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await AssignmentRepo.AddAsync(assignment);

        await PostAsync(HunterId);

        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/games/{GameId}/assignments/next-availability");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenForAsync(HunterId));
        var response = await Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var availability = await response.Content.ReadFromJsonAsync<NextAssignmentAvailabilityDto>();
        Assert.NotNull(availability);
        Assert.NotNull(availability.AvailableAt);
        // The cooldown anchors from the abandon (now), not the long-elapsed assignment time.
        Assert.True(availability.AvailableAt > DateTimeOffset.UtcNow.AddMinutes(29));
    }

    [Fact]
    public async Task Reroll_OnRevengeAssignment_KeepsIsRevenge()
    {
        await SeedActiveGameAsync();
        var assignment = Assignment.Create(GameId, HunterId, TargetId, [AloneCondition.Create()], isRevenge: true);
        await AssignmentRepo.AddAsync(assignment);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/games/{GameId}/assignment/reroll");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenForAsync(HunterId));
        var response = await Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<AssignmentDto>();
        Assert.NotNull(result);
        Assert.True(result.IsRevenge);
        Assert.Equal(TargetId, result.Target.Id);
        Assert.True((await AssignmentRepo.GetByIdAsync(assignment.Id))!.IsRevenge);
    }
}
