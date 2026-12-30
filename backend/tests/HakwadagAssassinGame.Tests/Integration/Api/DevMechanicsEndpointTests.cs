using System.Net;
using System.Net.Http.Json;
using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Integration.Api;

public sealed class DevMechanicsEndpointTests : ApiTestBase
{
    public DevMechanicsEndpointTests(CustomWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task SetScore_UpdatesLeaderboardAndBehindState()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        var token = await CreateTokenAsync(alice);

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/players/{bob.Id}/score",
            new { score = 500 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScoreResponse>();
        Assert.NotNull(body);
        Assert.Equal(500, body.Score);

        var leaderboardResponse = await AuthenticatedGetAsync($"/api/games/{game.Id}/leaderboard", token);
        Assert.Equal(HttpStatusCode.OK, leaderboardResponse.StatusCode);
        var leaderboard = await leaderboardResponse.Content.ReadFromJsonAsync<List<LeaderboardEntryDto>>();
        Assert.NotNull(leaderboard);
        var bobEntry = leaderboard.Single(entry => entry.Player.Id == bob.Id);
        Assert.Equal(500, bobEntry.Score);
        Assert.Equal(bob.Id, leaderboard[0].Player.Id);

        var memberships = await GamePlayerRepo.GetByGameIdAsync(game.Id);
        var reloadedGame = await GameRepo.GetByIdAsync(game.Id);
        Assert.NotNull(reloadedGame);
        Assert.True(RevengeRules.IsBehind(reloadedGame, memberships, alice.Id));
        Assert.False(RevengeRules.IsBehind(reloadedGame, memberships, bob.Id));
    }

    [Fact]
    public async Task SetScore_NegativeScoreReturnsBadRequest()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/players/{alice.Id}/score",
            new { score = -1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task BackdatedTag_BackdatesTimestampsAndOpensFreshGrudgeForTarget()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var carol = await SeedPlayerAsync("carol@test.com", "Carol");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, carol.Id));

        var aliceAssignment = CreateAssignment(game, alice, bob);
        var bobAssignment = CreateAssignment(game, bob, carol);
        await AssignmentRepo.AddAsync(aliceAssignment);
        await AssignmentRepo.AddAsync(bobAssignment);

        var submittedAt = DateTimeOffset.UtcNow.AddHours(-5);
        var resolvedAt = submittedAt.AddMinutes(1);

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/backdated-tag",
            new { hunterId = alice.Id, targetId = bob.Id, submittedAt, resolvedAt });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tag = await response.Content.ReadFromJsonAsync<TagSubmissionDto>();
        Assert.NotNull(tag);
        Assert.Equal(TagStatus.Confirmed, tag.Status);
        Assert.Equal(submittedAt, tag.SubmittedAt, TimeSpan.FromMilliseconds(1));
        Assert.NotNull(tag.ResolvedAt);
        Assert.Equal(resolvedAt, tag.ResolvedAt.Value, TimeSpan.FromMilliseconds(1));

        var reloadedBobAssignment = await AssignmentRepo.GetByIdAsync(bobAssignment.Id);
        Assert.NotNull(reloadedBobAssignment);
        Assert.True(reloadedBobAssignment.AssignedAt < submittedAt);

        // Bob completes his assignment; Alice's backdated tag landed after it was assigned,
        // so Bob should receive a fresh grudge offer instead of a normal replacement.
        var submitResponse = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/submit-tag",
            new
            {
                playerId = bob.Id,
                assignmentId = bobAssignment.Id,
                conditionId = reloadedBobAssignment.Conditions[0].Id
            });
        Assert.Equal(HttpStatusCode.OK, submitResponse.StatusCode);
        var pending = await submitResponse.Content.ReadFromJsonAsync<TagSubmissionDto>();
        Assert.NotNull(pending);

        var confirmResponse = await Client.PostAsJsonAsync(
            $"/api/dev/tags/{pending.Id}/confirm",
            new { });
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);

        var bobMembership = await GamePlayerRepo.GetAsync(game.Id, bob.Id);
        Assert.NotNull(bobMembership);
        Assert.NotNull(bobMembership.GrudgeOffer);
        Assert.Equal([alice.Id], bobMembership.GrudgeOffer.CandidatePlayerIds);
        Assert.Null(await AssignmentRepo.GetActiveByHunterIdAsync(game.Id, bob.Id));
    }

    [Fact]
    public async Task BackdatedTags_ExcludedFromHatTrickWhenOutsideWindow()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var carol = await SeedPlayerAsync("carol@test.com", "Carol");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, carol.Id));
        await AssignmentRepo.AddAsync(CreateAssignment(game, alice, bob));

        var now = DateTimeOffset.UtcNow;
        var firstSubmittedAt = now.AddHours(-30);
        var firstTag = await ConfirmBackdatedTagAsync(game, alice, bob.Id, firstSubmittedAt);
        Assert.Equal(firstSubmittedAt, firstTag.SubmittedAt, TimeSpan.FromMilliseconds(1));

        var secondAssignment = await RequireActiveAssignmentAsync(game, alice);
        await ConfirmBackdatedTagAsync(game, alice, secondAssignment.TargetId, now.AddHours(-2));

        var thirdAssignment = await RequireActiveAssignmentAsync(game, alice);
        await ConfirmBackdatedTagAsync(game, alice, thirdAssignment.TargetId, now.AddHours(-1));

        var aliceMembership = await GamePlayerRepo.GetAsync(game.Id, alice.Id);
        Assert.NotNull(aliceMembership);
        Assert.DoesNotContain(aliceMembership.Badges, badge => badge.Type == BadgeType.HatTrick);
    }

    [Fact]
    public async Task BackdatedTags_WithinWindow_AwardHatTrickAtBackdatedResolutionTime()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var carol = await SeedPlayerAsync("carol@test.com", "Carol");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, carol.Id));
        await AssignmentRepo.AddAsync(CreateAssignment(game, alice, bob));

        var now = DateTimeOffset.UtcNow;
        await ConfirmBackdatedTagAsync(game, alice, bob.Id, now.AddHours(-20));

        var secondAssignment = await RequireActiveAssignmentAsync(game, alice);
        await ConfirmBackdatedTagAsync(game, alice, secondAssignment.TargetId, now.AddHours(-10));

        var thirdAssignment = await RequireActiveAssignmentAsync(game, alice);
        var thirdSubmittedAt = now.AddHours(-1);
        var thirdResolvedAt = thirdSubmittedAt.AddMinutes(1);
        await ConfirmBackdatedTagAsync(
            game,
            alice,
            thirdAssignment.TargetId,
            thirdSubmittedAt,
            thirdResolvedAt);

        var aliceMembership = await GamePlayerRepo.GetAsync(game.Id, alice.Id);
        Assert.NotNull(aliceMembership);
        var hatTrick = Assert.Single(aliceMembership.Badges, badge => badge.Type == BadgeType.HatTrick);
        Assert.Equal(thirdResolvedAt, hatTrick.AwardedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task SetScheduledEnd_UpdatesAndClearsGameEndTime()
    {
        var game = await SeedGameAsync(status: GameStatus.Active);
        var endsAt = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var setResponse = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/scheduled-end",
            new { endsAt });
        Assert.Equal(HttpStatusCode.NoContent, setResponse.StatusCode);

        var reloaded = await GameRepo.GetByIdAsync(game.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(endsAt, reloaded.ScheduledEndAt);

        var clearResponse = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/scheduled-end",
            new { endsAt = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, clearResponse.StatusCode);

        var cleared = await GameRepo.GetByIdAsync(game.Id);
        Assert.NotNull(cleared);
        Assert.Null(cleared.ScheduledEndAt);
    }

    [Fact]
    public async Task SetCreatedAt_MovesStartTimeBackAndKeepsScheduledEnd()
    {
        var game = await SeedGameAsync(status: GameStatus.Active);
        var endsAt = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var setEndResponse = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/scheduled-end",
            new { endsAt });
        Assert.Equal(HttpStatusCode.NoContent, setEndResponse.StatusCode);

        var before = DateTimeOffset.UtcNow;
        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/created-at",
            new { hoursAgo = 12 });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var reloaded = await GameRepo.GetByIdAsync(game.Id);
        Assert.NotNull(reloaded);
        Assert.InRange(
            reloaded.CreatedAt,
            before.AddHours(-12).AddSeconds(-5),
            DateTimeOffset.UtcNow.AddHours(-12).AddSeconds(5));
        Assert.Equal(endsAt, reloaded.ScheduledEndAt);
    }

    [Fact]
    public async Task SetCreatedAt_NegativeHoursAgoReturnsBadRequest()
    {
        var game = await SeedGameAsync(status: GameStatus.Active);
        var originalCreatedAt = game.CreatedAt;

        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/created-at",
            new { hoursAgo = -1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var reloaded = await GameRepo.GetByIdAsync(game.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(originalCreatedAt, reloaded.CreatedAt);
    }

    [Fact]
    public async Task SetCreatedAt_StartAfterScheduledEndReturnsBadRequest()
    {
        var game = await SeedGameAsync(status: GameStatus.Active);
        var pastEnd = DateTimeOffset.UtcNow.AddHours(-1);
        var setEndResponse = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/scheduled-end",
            new { endsAt = pastEnd });
        Assert.Equal(HttpStatusCode.NoContent, setEndResponse.StatusCode);
        var originalCreatedAt = game.CreatedAt;

        // New start (now) would land after the scheduled end in the past.
        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/created-at",
            new { hoursAgo = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var reloaded = await GameRepo.GetByIdAsync(game.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(originalCreatedAt, reloaded.CreatedAt);
    }

    [Fact]
    public async Task ForceAssignment_CreatesAssignmentDespiteCooldown()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var carol = await SeedPlayerAsync("carol@test.com", "Carol");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, carol.Id));

        // A completed assignment created just now keeps Alice in the cooldown window.
        var completed = Assignment.Create(
            game.Id,
            alice.Id,
            bob.Id,
            [AloneCondition.Create()],
            assignedAt: DateTimeOffset.UtcNow);
        completed.Complete();
        await AssignmentRepo.AddAsync(completed);

        var response = await Client.PostAsync(
            $"/api/dev/games/{game.Id}/players/{alice.Id}/force-assignment",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<DevForceAssignmentResultDto>();
        Assert.NotNull(result);
        Assert.NotNull(result.Assignment);
        Assert.NotEqual(alice.Id, result.Assignment.Target.Id);
        Assert.Null(result.GrudgeOffer);

        var active = await AssignmentRepo.GetActiveByHunterIdAsync(game.Id, alice.Id);
        Assert.NotNull(active);
        Assert.NotEqual(completed.Id, active.Id);
    }

    [Fact]
    public async Task ForceAssignment_WithPendingGrudgeOffer_ReturnsOfferInsteadOfForcing()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var carol = await SeedPlayerAsync("carol@test.com", "Carol");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, carol.Id));

        var now = DateTimeOffset.UtcNow;
        var bobTaggedAlice = Assignment.Create(
            game.Id, bob.Id, alice.Id, [AloneCondition.Create()], assignedAt: now.AddMinutes(-5));
        bobTaggedAlice.Complete();
        await AssignmentRepo.AddAsync(bobTaggedAlice);
        var bobTag = TagSubmission.Create(
            bobTaggedAlice.Id, bob.Id, alice.Id, bobTaggedAlice.Conditions[0].Id, submittedAt: now.AddMinutes(-1));
        bobTag.Confirm(now);
        await TagRepo.AddAsync(bobTag);

        await GamePlayerRepo.UpdateAsync(new GamePlayer(
            game.Id,
            alice.Id,
            GameRole.Creator,
            grudgeOffer: new GrudgeOffer([bob.Id], now, now.AddHours(24))));

        var response = await Client.PostAsync(
            $"/api/dev/games/{game.Id}/players/{alice.Id}/force-assignment",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<DevForceAssignmentResultDto>();
        Assert.NotNull(result);
        Assert.Null(result.Assignment);
        Assert.NotNull(result.GrudgeOffer);
        var candidate = Assert.Single(result.GrudgeOffer.Candidates);
        Assert.Equal(bob.Id, candidate.Id);
        Assert.Equal("Bob", candidate.DisplayName);
        Assert.Null(await AssignmentRepo.GetActiveByHunterIdAsync(game.Id, alice.Id));
    }

    [Fact]
    public async Task DevAssignments_IncludeConditionDescriptions()
    {
        var alice = await SeedPlayerAsync("alice@test.com", "Alice");
        var bob = await SeedPlayerAsync("bob@test.com", "Bob");
        var game = await SeedGameAsync(creator: alice, status: GameStatus.Active);
        await GamePlayerRepo.AddAsync(GamePlayer.Create(game.Id, bob.Id));
        var assignment = CreateAssignment(game, alice, bob);
        await AssignmentRepo.AddAsync(assignment);

        var response = await Client.GetAsync($"/api/dev/games/{game.Id}/assignments");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<List<DevAssignmentDto>>();
        Assert.NotNull(body);
        var dto = Assert.Single(body);
        Assert.Equal(assignment.Id, dto.Id);
        var condition = Assert.Single(dto.Conditions);
        Assert.Equal(assignment.Conditions[0].Id, condition.Id);
        Assert.False(string.IsNullOrWhiteSpace(condition.Description));
    }

    private static Assignment CreateAssignment(Game game, Player hunter, Player target) =>
        Assignment.Create(game.Id, hunter.Id, target.Id, [AloneCondition.Create()]);

    private async Task<TagSubmissionDto> ConfirmBackdatedTagAsync(
        Game game,
        Player hunter,
        Guid targetId,
        DateTimeOffset submittedAt,
        DateTimeOffset? resolvedAt = null)
    {
        var response = await Client.PostAsJsonAsync(
            $"/api/dev/games/{game.Id}/backdated-tag",
            new
            {
                hunterId = hunter.Id,
                targetId,
                submittedAt,
                resolvedAt = resolvedAt ?? submittedAt.AddMinutes(1)
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tag = await response.Content.ReadFromJsonAsync<TagSubmissionDto>();
        Assert.NotNull(tag);
        Assert.Equal(TagStatus.Confirmed, tag.Status);
        return tag;
    }

    private async Task<Assignment> RequireActiveAssignmentAsync(Game game, Player hunter)
    {
        var assignment = await AssignmentRepo.GetActiveByHunterIdAsync(game.Id, hunter.Id);
        Assert.NotNull(assignment);
        return assignment;
    }

    private sealed record ScoreResponse(int Score);
}
