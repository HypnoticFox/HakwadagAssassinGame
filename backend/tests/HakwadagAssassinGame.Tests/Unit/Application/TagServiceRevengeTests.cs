using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using HakwadagAssassinGame.Tests.Integration.Api;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Unit.Application;

/// <summary>
/// Covers the revenge, comeback and badge flows of <see cref="TagService"/> against the JSON
/// round-tripping in-memory repositories, with push, realtime and feed services substituted.
/// </summary>
public sealed class TagServiceRevengeTests
{
    private readonly Harness harness = new();
    private TagService Sut => harness.Service;

    // ── Grudge offers ────────────────────────────────────────────────────

    [Fact]
    public async Task CreateReplacementIfReadyAsync_TaggedSinceLastAssignment_OffersRevengeInsteadOfAssigning()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        var membership = await harness.GamePlayers.GetAsync(game.Id, harness.A.Id);
        var offer = Assert.IsType<GrudgeOffer>(membership!.GrudgeOffer);
        Assert.Equal([harness.B.Id], offer.CandidatePlayerIds);
        Assert.Equal(offer.OfferedAt.AddHours(game.GrudgeOfferExpiryHours), offer.ExpiresAt);
        Assert.Null(await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id));
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.grudgeOffer"
                && template.Params!["tagger"] == "B"
                && template.FallbackBody == "B tagged you — claim revenge?"
                && template.Url == $"/games/{game.Id}/assignment"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_TaggedBeforeLastCompletedAssignmentWasAssigned_CreatesNormalAssignment()
    {
        // B tagged A at -5h; A's own assignment was assigned at -3h and resolved at -2h, so the tag is stale.
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-5));
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-2));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.True(created);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        var assignment = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(assignment);
        Assert.False(assignment.IsRevenge);
        Assert.NotEqual(harness.A.Id, assignment.TargetId);
        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Is<PushTemplate>(template => template.Key == "push.grudgeOffer"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_PendingOffer_WaitsForTheHunter()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));
        await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        Assert.Null(await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id));
        await harness.Push.Received(1).SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Is<PushTemplate>(template => template.Key == "push.grudgeOffer"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_ExpiredOffer_AutoClaimsNormalAssignment()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));
        await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);
        var membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        membership.SetGrudgeOffer(new GrudgeOffer(
            [harness.B.Id],
            DateTimeOffset.UtcNow.AddHours(-25),
            DateTimeOffset.UtcNow.AddMinutes(-1)));
        await harness.GamePlayers.UpdateAsync(membership);

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.True(created);
        membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        Assert.Null(membership.GrudgeOffer);
        var assignment = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(assignment);
        Assert.False(assignment.IsRevenge);
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.assignment"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AbandonAssignment_KeepsOutstandingGrudge_ReoffersAfterCooldown()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        // B tagged A recently — an outstanding grudge A has not settled.
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));
        await harness.AddActiveAssignmentAsync(harness.A, harness.C);

        await Sut.AbandonAssignmentAsync(harness.A.Id, game.Id);

        // Abandoning is not completing: the grudge from B stays fresh, so the
        // next replacement re-offers B instead of silently clearing it.
        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        Assert.Equal(
            [harness.B.Id],
            (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer?.CandidatePlayerIds);
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_NonParticipatingHunter_GetsNoOffer()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        var nonParticipating = GamePlayer.Create(game.Id, harness.B.Id);
        nonParticipating.SetParticipating(false);
        await harness.GamePlayers.AddAsync(nonParticipating);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.True(created);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_TaggerLeftGame_GetsNoOffer()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        var leftTagger = GamePlayer.Create(game.Id, harness.B.Id);
        leftTagger.Deactivate();
        await harness.GamePlayers.AddAsync(leftTagger);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.True(created);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_TaggedWhileHoldingAssignment_OffersRevengeOnceItCompleted()
    {
        // B tagged A while A was working on the assignment that was assigned at -2h and resolved at -1h.
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-1));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-90));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        Assert.Null(await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id));
        Assert.Equal([harness.B.Id], (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer?.CandidatePlayerIds);
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_MultipleOutstandingTaggers_OffersAllCandidates()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddResolvedAssignmentAsync(harness.A, harness.C, completedAt: DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-30));
        await harness.AddConfirmedTagAsync(harness.C, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        var offer = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer;
        Assert.NotNull(offer);
        Assert.Equal([harness.C.Id, harness.B.Id], offer.CandidatePlayerIds);
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.grudgeOfferMultiple"
                && template.Params!["tagger"] == "C"
                && template.Params["count"] == "1"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_SettledGrudge_IsExcludedFromCandidates()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        // B tags A, A tags B back (settled), then C tags A.
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-5));
        await harness.AddConfirmedTagAsync(harness.A, harness.B, DateTimeOffset.UtcNow.AddHours(-4));
        await harness.AddConfirmedTagAsync(harness.C, harness.A, DateTimeOffset.UtcNow.AddHours(-3));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        var offer = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer;
        Assert.NotNull(offer);
        Assert.Equal([harness.C.Id], offer.CandidatePlayerIds);
    }

    // ── Revenge never twice in a row ─────────────────────────────────────

    [Fact]
    public async Task CreateReplacementIfReadyAsync_MostRecentCompletedIsRevenge_SkipsOfferAndCreatesNormalAssignment()
    {
        // A's most recent completed assignment is revenge, and B tagged A since then.
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-2), isRevenge: true);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.True(created);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        var assignment = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(assignment);
        Assert.False(assignment.IsRevenge);
        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Is<PushTemplate>(template => template.Key == "push.grudgeOffer"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_MostRecentCompletedIsNormal_OffersRevengeAsUsual()
    {
        // A's most recent completed assignment is normal, so the fresh grudge still produces an offer.
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-10));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        var offer = Assert.IsType<GrudgeOffer>((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        Assert.Equal([harness.B.Id], offer.CandidatePlayerIds);
        Assert.Null(await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id));
    }

    [Fact]
    public async Task CreateReplacementIfReadyAsync_AfterForcedNormalCompletes_OutstandingGrudgeOffersAgain()
    {
        // A's most recent completed assignment is revenge with an outstanding grudge from B, so the
        // offer is skipped and a normal assignment is forced. The grudge stays outstanding and, once
        // that normal assignment completes and B tags A again, it yields a fresh offer as usual.
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-6), isRevenge: true);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-5));

        var created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.True(created);
        var normal = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(normal);
        Assert.False(normal.IsRevenge);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);

        // A completes the forced normal assignment, then B tags A once more.
        await harness.CompleteActiveAssignmentAsync(harness.A);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow);

        created = await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        Assert.False(created);
        var offer = Assert.IsType<GrudgeOffer>((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        Assert.Equal([harness.B.Id], offer.CandidatePlayerIds);
    }

    // ── Claims ───────────────────────────────────────────────────────────

    [Fact]
    public async Task ClaimRevengeAsync_PendingOffer_CreatesRevengeAssignmentOnTagger()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.OfferGrudgeAsync(harness.A, harness.B);

        var result = await Sut.ClaimRevengeAsync(harness.A.Id, game.Id, null);

        Assert.True(result.IsRevenge);
        Assert.False(result.CanSwitchToRevenge);
        Assert.Equal(harness.B.Id, result.Target.Id);
        Assert.Equal("B", result.Target.DisplayName);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        var assignment = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(assignment);
        Assert.True(assignment.IsRevenge);
        Assert.Equal(harness.B.Id, assignment.TargetId);
        Assert.NotEmpty(assignment.Conditions);
        await harness.Notifier.Received(1).AssignmentChangedAsync(game.Id.ToString(), harness.A.Id.ToString(), Arg.Any<CancellationToken>());
        // Claiming revenge is user-initiated, so no push notification is sent.
        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Any<PushTemplate>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClaimRevengeAsync_WithExplicitCandidate_CreatesAssignmentOnThatPlayer()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        var membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        membership.SetGrudgeOffer(new GrudgeOffer(
            [harness.B.Id, harness.C.Id], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await harness.GamePlayers.UpdateAsync(membership);

        var result = await Sut.ClaimRevengeAsync(harness.A.Id, game.Id, harness.C.Id);

        Assert.True(result.IsRevenge);
        Assert.Equal(harness.C.Id, result.Target.Id);
        Assert.Equal("C", result.Target.DisplayName);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        var assignment = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(assignment);
        Assert.True(assignment.IsRevenge);
        Assert.Equal(harness.C.Id, assignment.TargetId);
    }

    [Fact]
    public async Task ClaimRevengeAsync_WithNonCandidate_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        var membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        membership.SetGrudgeOffer(new GrudgeOffer(
            [harness.B.Id], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(24)));
        await harness.GamePlayers.UpdateAsync(membership);

        await Assert.ThrowsAsync<InvalidGameStateException>(
            () => Sut.ClaimRevengeAsync(harness.A.Id, game.Id, harness.C.Id));

        Assert.NotNull((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
    }

    [Fact]
    public async Task ClaimRevengeAsync_ExpiredOffer_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.OfferGrudgeAsync(harness.A, harness.B, expiresIn: TimeSpan.FromMinutes(-1));

        await Assert.ThrowsAsync<InvalidGameStateException>(() => Sut.ClaimRevengeAsync(harness.A.Id, game.Id, null));

        Assert.Empty(await harness.Assignments.GetByGameIdAsync(game.Id));
    }

    [Fact]
    public async Task ClaimRevengeAsync_NoOffer_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);

        await Assert.ThrowsAsync<InvalidGameStateException>(() => Sut.ClaimRevengeAsync(harness.A.Id, game.Id, null));
    }

    [Fact]
    public async Task ClaimRevengeAsync_NotMember_ThrowsUnauthorizedException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);

        await Assert.ThrowsAsync<UnauthorizedException>(() => Sut.ClaimRevengeAsync(harness.Outsider.Id, game.Id, null));
    }

    [Fact]
    public async Task ClaimNormalAsync_PendingOffer_ClearsOfferAndCreatesNormalAssignment()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.OfferGrudgeAsync(harness.A, harness.B);

        var result = await Sut.ClaimNormalAsync(harness.A.Id, game.Id);

        Assert.False(result.IsRevenge);
        Assert.NotNull(result.Target);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        var assignment = Assert.Single(await harness.Assignments.GetByGameIdAsync(game.Id));
        Assert.False(assignment.IsRevenge);
        Assert.Equal(result.Id, assignment.Id);
    }

    // ── Switch to revenge ────────────────────────────────────────────────

    [Fact]
    public async Task SwitchToRevengeAsync_BehindHunter_RetargetsActiveAssignmentToTagger()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C);
        var originalConditionIds = assignment.Conditions.Select(condition => condition.Id).ToList();
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));

        var result = await Sut.SwitchToRevengeAsync(harness.A.Id, game.Id, null);

        Assert.True(result.IsRevenge);
        Assert.Equal(harness.B.Id, result.Target.Id);
        Assert.Equal(assignment.Id, result.Id);
        var stored = await harness.Assignments.GetByIdAsync(assignment.Id);
        Assert.True(stored!.IsRevenge);
        Assert.Equal(harness.B.Id, stored.TargetId);
        Assert.NotEmpty(stored.Conditions);
        Assert.NotEqual(originalConditionIds, stored.Conditions.Select(condition => condition.Id).ToList());
        await harness.Notifier.Received(1).AssignmentChangedAsync(game.Id.ToString(), harness.A.Id.ToString(), Arg.Any<CancellationToken>());
        // Switching to revenge is user-initiated, so no push notification is sent.
        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Any<PushTemplate>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SwitchToRevengeAsync_WithExplicitCandidate_RetargetsToThatPlayer()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-2));
        await harness.AddConfirmedTagAsync(harness.D, harness.A, DateTimeOffset.UtcNow.AddHours(-1));

        var result = await Sut.SwitchToRevengeAsync(harness.A.Id, game.Id, harness.B.Id);

        Assert.True(result.IsRevenge);
        Assert.Equal(harness.B.Id, result.Target.Id);
        Assert.Equal(assignment.Id, result.Id);
        var stored = await harness.Assignments.GetByIdAsync(assignment.Id);
        Assert.True(stored!.IsRevenge);
        Assert.Equal(harness.B.Id, stored.TargetId);
    }

    [Fact]
    public async Task SwitchToRevengeAsync_AlreadyRevenge_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C, isRevenge: true);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));

        await Assert.ThrowsAsync<InvalidGameStateException>(() => Sut.SwitchToRevengeAsync(harness.A.Id, game.Id, null));

        var stored = await harness.Assignments.GetByIdAsync(assignment.Id);
        Assert.True(stored!.IsRevenge);
        Assert.Equal(harness.C.Id, stored.TargetId);
    }

    [Fact]
    public async Task SwitchToRevengeAsync_NotBehind_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));

        await Assert.ThrowsAsync<InvalidGameStateException>(() => Sut.SwitchToRevengeAsync(harness.A.Id, game.Id, null));

        Assert.Equal(harness.C.Id, (await harness.Assignments.GetByIdAsync(assignment.Id))!.TargetId);
    }

    [Fact]
    public async Task SwitchToRevengeAsync_NeverTagged_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddActiveAssignmentAsync(harness.A, harness.C);

        await Assert.ThrowsAsync<InvalidGameStateException>(() => Sut.SwitchToRevengeAsync(harness.A.Id, game.Id, null));
    }

    [Fact]
    public async Task SwitchToRevengeAsync_PendingOutgoingTag_ThrowsInvalidGameStateException()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));
        await harness.Tags.AddAsync(TagSubmission.Create(assignment.Id, harness.A.Id, harness.C.Id, assignment.Conditions[0].Id));

        await Assert.ThrowsAsync<InvalidGameStateException>(() => Sut.SwitchToRevengeAsync(harness.A.Id, game.Id, null));
    }

    // ── Reroll interplay ─────────────────────────────────────────────────

    [Fact]
    public async Task ConfirmTagAsync_TaggedWhileHoldingTheCompletedAssignment_OffersRevengeInsteadOfReplacing()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C, assignedAt: DateTimeOffset.UtcNow.AddHours(-1));
        var submission = TagSubmission.Create(assignment.Id, harness.A.Id, harness.C.Id, assignment.Conditions[0].Id);
        await harness.Tags.AddAsync(submission);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-30));

        await Sut.ConfirmTagAsync(harness.C.Id, submission.Id);

        Assert.Equal(100, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
        Assert.Null(await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id));
        Assert.Equal([harness.B.Id], (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer?.CandidatePlayerIds);
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.grudgeOffer"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmTagAsync_TaggedBeforeTheCompletedAssignmentWasAssigned_CreatesNormalReplacement()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var assignment = await harness.AddActiveAssignmentAsync(harness.A, harness.C, assignedAt: DateTimeOffset.UtcNow.AddHours(-1));
        var submission = TagSubmission.Create(assignment.Id, harness.A.Id, harness.C.Id, assignment.Conditions[0].Id);
        await harness.Tags.AddAsync(submission);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-2));

        await Sut.ConfirmTagAsync(harness.C.Id, submission.Id);

        var replacement = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.NotNull(replacement);
        Assert.False(replacement.IsRevenge);
        Assert.NotEqual(assignment.Id, replacement.Id);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.GrudgeOffer);
        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Is<PushTemplate>(template => template.Key == "push.grudgeOffer"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RerollConditionsAsync_RevengeAssignment_KeepsRevengeAndTarget()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddActiveAssignmentAsync(harness.A, harness.B, isRevenge: true);

        var result = await Sut.RerollConditionsAsync(harness.A.Id, game.Id);

        Assert.True(result.IsRevenge);
        Assert.Equal(harness.B.Id, result.Target.Id);
        Assert.Equal(game.MaxRerollsPerPlayer - 1, result.RerollsRemaining);
        var stored = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        Assert.True(stored!.IsRevenge);
        Assert.Equal(harness.B.Id, stored.TargetId);
        Assert.Equal(1, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.RerollsUsed);
    }

    // ── Points and badges at confirmation ────────────────────────────────

    [Fact]
    public async Task ConfirmTagAsync_RevengeTagByBehindHunter_StacksBonusesAndAwardsRevengeBadge()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));
        var (assignment, submission) = await harness.SubmitTagAsync(harness.A, harness.B, isRevenge: true);

        await Sut.ConfirmTagAsync(harness.B.Id, submission.Id);

        // 100 base + 50 comeback (never tagged) + 50 revenge.
        Assert.Equal(200, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
        Assert.Equal(100, (await harness.Tags.GetByIdAsync(submission.Id))!.BonusPoints);
        var badges = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Badges;
        Assert.Equal([BadgeType.Revenge], badges.Select(badge => badge.Type));
        Assert.Equal(harness.B.Id, badges[0].RelatedPlayerId);
        await harness.Feed.Received(1).RecordBadgeAwardedAsync(
            game.Id, BadgeType.Revenge, harness.A.Id, "A", harness.B.Id, "B", game.CreatedAt, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmTagAsync_RevengeTagByHunterWhoTaggedRecently_AwardsOnlyRevengeBonus()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 600);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-3));
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-1));
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.B, isRevenge: true);

        await Sut.ConfirmTagAsync(harness.B.Id, submission.Id);

        // 100 base + 50 revenge; the tag an hour ago is inside the 12-hour comeback window.
        Assert.Equal(150, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
    }

    [Fact]
    public async Task ConfirmTagAsync_NormalTagByBehindHunterWhoNeverTagged_AwardsComebackBonusOnly()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.C);

        await Sut.ConfirmTagAsync(harness.C.Id, submission.Id);

        Assert.Equal(150, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
        Assert.Equal(50, (await harness.Tags.GetByIdAsync(submission.Id))!.BonusPoints);
        Assert.Equal([BadgeType.FirstBlood], (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Badges.Select(badge => badge.Type));
    }

    [Fact]
    public async Task ConfirmTagAsync_RevengeTagByHunterWhoIsNotBehind_AwardsNoBonus()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.B, isRevenge: true);

        await Sut.ConfirmTagAsync(harness.B.Id, submission.Id);

        Assert.Equal(100, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
        Assert.Equal(0, (await harness.Tags.GetByIdAsync(submission.Id))!.BonusPoints);
        Assert.Equal([BadgeType.Revenge], (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Badges.Select(badge => badge.Type));
    }

    [Fact]
    public async Task ConfirmTagAsync_YoungGame_BehindHunterClaimingGrudgeStillEarnsRevengeBonus()
    {
        // The passive comeback bonus is age-gated, but the active grudge/claim revenge bonus is not:
        // a behind hunter who claims a grudge in a 5-minute-old game still earns the revenge bonus.
        var game = await harness.StartGameAsync(createdAt: DateTimeOffset.UtcNow.AddMinutes(-5));
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddMinutes(-1));
        await harness.OfferGrudgeAsync(harness.A, harness.B);

        await Sut.ClaimRevengeAsync(harness.A.Id, game.Id, null);
        var assignment = await harness.Assignments.GetActiveByHunterIdAsync(game.Id, harness.A.Id);
        var submission = TagSubmission.Create(assignment!.Id, harness.A.Id, harness.B.Id, assignment.Conditions[0].Id);
        await harness.Tags.AddAsync(submission);

        await Sut.ConfirmTagAsync(harness.B.Id, submission.Id);

        // 100 base + 50 revenge; the comeback bonus is withheld because the game is younger than the window.
        Assert.Equal(150, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
        Assert.Equal(50, (await harness.Tags.GetByIdAsync(submission.Id))!.BonusPoints);
    }

    [Fact]
    public async Task ConfirmTagAsync_SecondTagBack_PersistsFeudBadgeAlongsideRevenge()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-4));
        await harness.AddConfirmedTagAsync(harness.A, harness.B, DateTimeOffset.UtcNow.AddHours(-3));
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.B);

        await Sut.ConfirmTagAsync(harness.B.Id, submission.Id);

        // The first tag-back (Revenge) was seeded directly; this second one escalates to Feud.
        Assert.Equal(
            [BadgeType.Feud],
            (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Badges.Select(badge => badge.Type));
    }

    [Fact]
    public async Task ConfirmTagAsync_ThirdTagInFinalHour_AwardsHatTrickAndFinalHour()
    {
        var game = await harness.StartGameAsync(scheduledEndIn: TimeSpan.FromHours(1));
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 1000);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-5));
        await harness.AddConfirmedTagAsync(harness.A, harness.D, DateTimeOffset.UtcNow.AddHours(-2));
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.C);

        await Sut.ConfirmTagAsync(harness.C.Id, submission.Id);

        // The tag falls in the final stretch and is the hunter's third confirmed tag within 24 hours.
        Assert.Equal(
            [BadgeType.FinalHour, BadgeType.HatTrick],
            (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Badges.Select(badge => badge.Type));
        await harness.Feed.Received(2).RecordBadgeAwardedAsync(
            game.Id, Arg.Any<BadgeType>(), harness.A.Id, Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<string>(), game.CreatedAt, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmTagAsync_TwoFinalStretchTagsBySamePlayer_AwardsSingleFinalHour()
    {
        // FinalHour is awarded at most once per player per game, even across multiple qualifying tags.
        var game = await harness.StartGameAsync(scheduledEndIn: TimeSpan.FromHours(1));
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 1000);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        // Seed an earlier tag so neither final-stretch tag is the game's first (FirstBlood).
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddHours(-5));

        await harness.ConfirmTagBetweenAsync(harness.A, harness.D);
        await harness.ConfirmTagBetweenAsync(harness.A, harness.C);

        var badges = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Badges;
        Assert.Equal(1, badges.Count(badge => badge.Type == BadgeType.FinalHour));
    }

    [Fact]
    public async Task VoidTagAsync_ConfirmedTagWithBonus_ReversesBonusPoints()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A, role: GameRole.Creator);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.B, isRevenge: true);
        await Sut.ConfirmTagAsync(harness.B.Id, submission.Id);

        await Sut.VoidTagAsync(harness.A.Id, submission.Id);

        Assert.Equal(0, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
    }

    [Fact]
    public async Task ConfirmTagAsync_FeedFailure_DoesNotFailTagResolution()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        harness.Feed.RecordBadgeAwardedAsync(
                Arg.Any<Guid>(), Arg.Any<BadgeType>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<string?>(),
                Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Feed is unavailable.")));
        var (_, submission) = await harness.SubmitTagAsync(harness.A, harness.C);

        var result = await Sut.ConfirmTagAsync(harness.C.Id, submission.Id);

        Assert.Equal(TagStatus.Confirmed, result.Status);
        Assert.Equal(150, (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.Score);
    }

    // ── Behind-episode push ──────────────────────────────────────────────

    [Fact]
    public async Task BehindEpisode_YoungGame_DoesNotNotify()
    {
        // A player who falls behind in a young game is not yet offered the switch, so no push is sent
        // and the behind episode is not marked as notified.
        var game = await harness.StartGameAsync(createdAt: DateTimeOffset.UtcNow.AddMinutes(-5));
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));
        await harness.AddActiveAssignmentAsync(harness.A, harness.C);

        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);

        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.BehindNotifiedAt);
        await harness.Push.DidNotReceive().SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BehindEpisode_NotifiesOnce_ThenAgainAfterExitingAndReentering()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-1));
        await harness.AddActiveAssignmentAsync(harness.A, harness.C);

        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);

        var membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        Assert.NotNull(membership.BehindNotifiedAt);
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.behind"
                && template.Params!["tagger"] == "B"
                && template.Params["tags"] == "4"
                && template.FallbackBody == "You're 4 tags behind the leader — switch to revenge on B?"
                && template.Url == $"/games/{game.Id}/assignment"),
            Arg.Any<CancellationToken>());

        // Still behind: no repeat push.
        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());

        // Leaves the behind episode: the flag is cleared without a push.
        membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        membership.AddScore(300);
        await harness.GamePlayers.UpdateAsync(membership);
        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.BehindNotifiedAt);
        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());

        // Behind again: notified again.
        membership = (await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!;
        membership.RemoveScore(300);
        await harness.GamePlayers.UpdateAsync(membership);
        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);
        Assert.NotNull((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.BehindNotifiedAt);
        await harness.Push.Received(2).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BehindEpisode_WithoutActiveAssignment_DoesNotNotifyUntilAssignmentCreated()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddConfirmedTagAsync(harness.B, harness.A, DateTimeOffset.UtcNow.AddHours(-3));
        // A's own assignment was assigned after that tag, so the replacement is a normal assignment.
        await harness.AddConfirmedTagAsync(harness.A, harness.C, DateTimeOffset.UtcNow.AddMinutes(-30));

        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);

        await harness.Push.DidNotReceive().SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.BehindNotifiedAt);

        // The replacement assignment triggers the behind check.
        await Sut.CreateReplacementIfReadyAsync(game.Id, harness.A.Id);

        await harness.Push.Received(1).SendNotificationAsync(
            harness.A.Id,
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BehindEpisode_WithRevengeAssignmentOrNoTagger_DoesNotNotify()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        await harness.AddActiveAssignmentAsync(harness.A, harness.C, isRevenge: true);

        await harness.ConfirmTagBetweenAsync(harness.C, harness.D);

        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Is<PushTemplate>(template => template.Key == "push.behind"),
            Arg.Any<CancellationToken>());
        Assert.Null((await harness.GamePlayers.GetAsync(game.Id, harness.A.Id))!.BehindNotifiedAt);
    }

    [Fact]
    public async Task BehindEpisode_WhenTagHistoryCannotBeLoaded_SkipsPushWithoutFailingConfirmation()
    {
        var game = await harness.StartGameAsync();
        await harness.AddMembershipAsync(harness.A);
        await harness.AddMembershipAsync(harness.B, score: 400);
        await harness.AddMembershipAsync(harness.C);
        await harness.AddMembershipAsync(harness.D);
        var (_, submission) = await harness.SubmitTagAsync(harness.C, harness.D);
        // Every tag lookup works except the per-assignment history query.
        var failingTags = Substitute.For<ITagSubmissionRepository>();
        failingTags.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => harness.Tags.GetByIdAsync(callInfo.Arg<Guid>()));
        failingTags.UpdateAsync(Arg.Any<TagSubmission>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => harness.Tags.UpdateAsync(callInfo.Arg<TagSubmission>()));
        failingTags.AddAsync(Arg.Any<TagSubmission>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => harness.Tags.AddAsync(callInfo.Arg<TagSubmission>()));
        failingTags.GetByAssignmentIdAsync(default, default)
            .ReturnsForAnyArgs(
                (Func<NSubstitute.Core.CallInfo, Task<IReadOnlyList<TagSubmission>>>)(_ =>
                    throw new InvalidOperationException("Redis is unavailable."))); var service = harness.CreateService(tagRepository: failingTags);

        var result = await service.ConfirmTagAsync(harness.D.Id, submission.Id);

        Assert.Equal(TagStatus.Confirmed, result.Status);
        Assert.Equal(100, (await harness.GamePlayers.GetAsync(game.Id, harness.C.Id))!.Score);
        Assert.Empty((await harness.GamePlayers.GetAsync(game.Id, harness.C.Id))!.Badges);
        await harness.Push.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Is<PushTemplate>(template => template.Key == "push.behind" || template.Key == "push.grudgeOffer"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Seeds a four-player game (A, B, C, D) with a separate outsider and wires the service under test.</summary>
    private sealed class Harness
    {
        public const string GameId = "00000000-0000-0000-0000-000000000001";

        public InMemoryGameRepository Games { get; } = new();
        public InMemoryPlayerRepository Players { get; } = new();
        public InMemoryGamePlayerRepository GamePlayers { get; } = new();
        public InMemoryAssignmentRepository Assignments { get; } = new();
        public InMemoryTagSubmissionRepository Tags { get; } = new();
        public IPushNotificationService Push { get; } = Substitute.For<IPushNotificationService>();
        public IGameEventNotifier Notifier { get; } = Substitute.For<IGameEventNotifier>();
        public IFeedService Feed { get; } = Substitute.For<IFeedService>();

        public Player A { get; } = Player.Create("a@test.com", "A", id: Guid.Parse("00000000-0000-0000-0000-00000000000a"));
        public Player B { get; } = Player.Create("b@test.com", "B", id: Guid.Parse("00000000-0000-0000-0000-00000000000b"));
        public Player C { get; } = Player.Create("c@test.com", "C", id: Guid.Parse("00000000-0000-0000-0000-00000000000c"));
        public Player D { get; } = Player.Create("d@test.com", "D", id: Guid.Parse("00000000-0000-0000-0000-00000000000d"));
        public Player Outsider { get; } = Player.Create("outsider@test.com", "Outsider", id: Guid.Parse("00000000-0000-0000-0000-00000000000e"));

        public Game Game { get; private set; } = null!;
        public TagService Service { get; private set; } = null!;

        public TagService CreateService(ITagSubmissionRepository? tagRepository = null, IAssignmentRepository? assignmentRepository = null) =>
            new(
                tagRepository ?? Tags,
                assignmentRepository ?? Assignments,
                Games,
                GamePlayers,
                Players,
                Push,
                new InMemoryConditionLibrary(),
                Notifier,
                Feed,
                Substitute.For<ILogger<TagService>>());

        public async Task<Game> StartGameAsync(TimeSpan? scheduledEndIn = null, DateTimeOffset? createdAt = null)
        {
            foreach (var player in new[] { A, B, C, D, Outsider })
            {
                await Players.AddAsync(player);
            }

            // No condition bonuses, so scores only reflect base points and bonuses. Games are aged past
            // the comeback window by default; tests that need a young game pass an explicit createdAt.
            Game = Game.Create(
                "Test",
                "CODE",
                scheduledEndIn is null ? null : DateTimeOffset.UtcNow + scheduledEndIn,
                10,
                100,
                confirmationTimeout: TimeSpan.FromMinutes(5),
                assignmentCooldownMinutes: 0,
                id: Guid.Parse(GameId),
                createdAt: createdAt ?? DateTimeOffset.UtcNow.AddHours(-13));
            Game.Start();
            await Games.AddAsync(Game);
            Service = CreateService();
            return Game;
        }

        public async Task<GamePlayer> AddMembershipAsync(Player player, int score = 0, GameRole role = GameRole.Player)
        {
            var membership = GamePlayer.Create(Game.Id, player.Id, role);
            membership.AddScore(score);
            await GamePlayers.AddAsync(membership);
            return membership;
        }

        public async Task<Assignment> AddActiveAssignmentAsync(
            Player hunter,
            Player target,
            bool isRevenge = false,
            DateTimeOffset? assignedAt = null)
        {
            var assignment = Assignment.Create(
                Game.Id,
                hunter.Id,
                target.Id,
                [AloneCondition.Create()],
                assignedAt: assignedAt,
                isRevenge: isRevenge);
            await Assignments.AddAsync(assignment);
            return assignment;
        }

        public async Task AddResolvedAssignmentAsync(Player hunter, Player target, DateTimeOffset completedAt)
        {
            var assignment = Assignment.Create(
                Game.Id,
                hunter.Id,
                target.Id,
                [AloneCondition.Create()],
                assignedAt: completedAt.AddHours(-1));
            assignment.Complete();
            await Assignments.AddAsync(assignment);
        }

        /// <summary>Adds a confirmed tag: the tagger's assignment on the target was completed at <paramref name="completedAt"/>.</summary>
        public async Task AddConfirmedTagAsync(Player hunter, Player target, DateTimeOffset completedAt, bool isRevenge = false)
        {
            var assignment = Assignment.Create(
                Game.Id,
                hunter.Id,
                target.Id,
                [AloneCondition.Create()],
                assignedAt: completedAt.AddHours(-1),
                isRevenge: isRevenge);
            assignment.Complete();
            await Assignments.AddAsync(assignment);
            var submission = TagSubmission.Create(
                assignment.Id,
                hunter.Id,
                target.Id,
                assignment.Conditions[0].Id,
                submittedAt: completedAt.AddMinutes(-1));
            submission.Confirm(completedAt);
            await Tags.AddAsync(submission);
        }

        public async Task<(Assignment Assignment, TagSubmission Submission)> SubmitTagAsync(Player hunter, Player target, bool isRevenge = false)
        {
            var assignment = await AddActiveAssignmentAsync(hunter, target, isRevenge);
            var submission = TagSubmission.Create(assignment.Id, hunter.Id, target.Id, assignment.Conditions[0].Id);
            await Tags.AddAsync(submission);
            return (assignment, submission);
        }

        /// <summary>Completes the hunter's active assignment with a confirmed tag, without triggering a replacement.</summary>
        public async Task CompleteActiveAssignmentAsync(Player hunter)
        {
            var assignment = await Assignments.GetActiveByHunterIdAsync(Game.Id, hunter.Id)
                ?? throw new InvalidOperationException("No active assignment for the hunter.");
            var submission = TagSubmission.Create(assignment.Id, hunter.Id, assignment.TargetId, assignment.Conditions[0].Id);
            submission.Confirm();
            await Tags.AddAsync(submission);
            assignment.Complete();
            await Assignments.UpdateAsync(assignment);
        }

        /// <summary>Adds and confirms a tag by <paramref name="hunter"/> on <paramref name="target"/> right now.</summary>
        public async Task ConfirmTagBetweenAsync(Player hunter, Player target)
        {
            var (_, submission) = await SubmitTagAsync(hunter, target);
            await Service.ConfirmTagAsync(target.Id, submission.Id);
        }

        public async Task OfferGrudgeAsync(Player hunter, Player tagger, TimeSpan? expiresIn = null)
        {
            var membership = (await GamePlayers.GetAsync(Game.Id, hunter.Id))!;
            var now = DateTimeOffset.UtcNow;
            membership.SetGrudgeOffer(new GrudgeOffer([tagger.Id], now, now + (expiresIn ?? TimeSpan.FromHours(24))));
            await GamePlayers.UpdateAsync(membership);
        }
    }
}
