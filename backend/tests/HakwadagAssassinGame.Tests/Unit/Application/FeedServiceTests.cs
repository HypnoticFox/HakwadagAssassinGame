using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class FeedServiceTests
{
    private readonly IFeedRepository feedRepository = Substitute.For<IFeedRepository>();
    private readonly IGameEventNotifier gameEventNotifier = Substitute.For<IGameEventNotifier>();
    private readonly FeedService sut;

    public FeedServiceTests()
    {
        sut = new FeedService(
            feedRepository,
            gameEventNotifier,
            Substitute.For<ILogger<FeedService>>());
    }

    [Fact]
    public async Task RecordTagConfirmed_AppendsAndNotifiesMappedEntry()
    {
        var gameId = Guid.NewGuid();
        var hunterId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var gameCreatedAt = DateTimeOffset.UtcNow.AddDays(-2);
        feedRepository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        gameEventNotifier.FeedUpdatedAsync(
                Arg.Any<string>(),
                Arg.Any<FeedEntryDto>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await sut.RecordTagConfirmedAsync(
            gameId,
            hunterId,
            "Hunter",
            targetId,
            "Target",
            "being alone",
            "in je eentje",
            gameCreatedAt);

        await feedRepository.Received(1).AppendAsync(
            Arg.Is<FeedEntry>(entry =>
                entry.GameId == gameId
                && entry.Type == FeedEventType.TagConfirmed
                && entry.ActorPlayerId == hunterId
                && entry.TargetPlayerId == targetId
                && entry.Text.Contains("Hunter", StringComparison.Ordinal)
                && entry.Text.Contains("Target", StringComparison.Ordinal)
                && entry.Text.Contains("being alone", StringComparison.Ordinal)
                && entry.TextNl!.Contains("in je eentje", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(entry.TextNl)),
            Arg.Any<CancellationToken>());
        await gameEventNotifier.Received(1).FeedUpdatedAsync(
            gameId.ToString(),
            Arg.Is<FeedEntryDto>(entry =>
                entry.Type == FeedEventType.TagConfirmed
                && entry.ActorPlayerId == hunterId
                && entry.TargetPlayerId == targetId
                && !string.IsNullOrWhiteSpace(entry.Id)
                && !string.IsNullOrWhiteSpace(entry.Text)
                && !string.IsNullOrWhiteSpace(entry.TextNl)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordTagConfirmed_WithOccurredAt_StampsEntryAtOccurredAt()
    {
        var gameId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow.AddHours(-5);
        FeedEntry? appended = null;
        feedRepository
            .When(repository => repository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>()))
            .Do(call => appended = call.Arg<FeedEntry>());

        await sut.RecordTagConfirmedAsync(
            gameId,
            Guid.NewGuid(),
            "Hunter",
            Guid.NewGuid(),
            "Target",
            "being alone",
            "in je eentje",
            DateTimeOffset.UtcNow.AddDays(-2),
            occurredAt);

        Assert.NotNull(appended);
        Assert.Equal(occurredAt, appended!.CreatedAt);
    }

    [Fact]
    public async Task RecordTagDenied_WithoutOccurredAt_StampsEntryAtCurrentTime()
    {
        var gameId = Guid.NewGuid();
        FeedEntry? appended = null;
        feedRepository
            .When(repository => repository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>()))
            .Do(call => appended = call.Arg<FeedEntry>());
        var before = DateTimeOffset.UtcNow;

        await sut.RecordTagDeniedAsync(
            gameId,
            Guid.NewGuid(),
            "Target",
            DateTimeOffset.UtcNow.AddDays(-1));

        var after = DateTimeOffset.UtcNow;
        Assert.NotNull(appended);
        Assert.InRange(appended!.CreatedAt, before, after);
    }

    [Fact]
    public async Task RecordLeadChange_WithOccurredAt_StampsEntryAtOccurredAt()
    {
        var gameId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow.AddHours(-3);
        FeedEntry? appended = null;
        feedRepository
            .When(repository => repository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>()))
            .Do(call => appended = call.Arg<FeedEntry>());

        await sut.RecordLeadChangeAsync(
            gameId,
            Guid.NewGuid(),
            "New Leader",
            null,
            null,
            DateTimeOffset.UtcNow.AddDays(-1),
            occurredAt);

        Assert.NotNull(appended);
        Assert.Equal(occurredAt, appended!.CreatedAt);
    }

    [Fact]
    public async Task RecordBadgeAwarded_WithOccurredAt_StampsEntryAtOccurredAt()
    {
        var gameId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow.AddHours(-5);
        FeedEntry? appended = null;
        feedRepository
            .When(repository => repository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>()))
            .Do(call => appended = call.Arg<FeedEntry>());

        await sut.RecordBadgeAwardedAsync(
            gameId,
            BadgeType.Feud,
            Guid.NewGuid(),
            "Hunter",
            Guid.NewGuid(),
            "Target",
            DateTimeOffset.UtcNow.AddDays(-1),
            occurredAt);

        Assert.NotNull(appended);
        Assert.Equal(occurredAt, appended!.CreatedAt);
    }

    [Fact]
    public async Task RecordTagDenied_AppendsVagueEntryWithoutActor()
    {
        var gameId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        feedRepository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        gameEventNotifier.FeedUpdatedAsync(
                Arg.Any<string>(),
                Arg.Any<FeedEntryDto>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await sut.RecordTagDeniedAsync(
            gameId,
            targetId,
            "Target",
            DateTimeOffset.UtcNow.AddDays(-1));

        await feedRepository.Received(1).AppendAsync(
            Arg.Is<FeedEntry>(entry =>
                entry.Type == FeedEventType.TagDenied
                && entry.ActorPlayerId == null
                && entry.TargetPlayerId == targetId
                && entry.Text.Contains("Target", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(entry.TextNl)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordLeadChange_AppendsNewAndPreviousLeaderIds()
    {
        var gameId = Guid.NewGuid();
        var newLeaderId = Guid.NewGuid();
        var oldLeaderId = Guid.NewGuid();
        feedRepository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        gameEventNotifier.FeedUpdatedAsync(
                Arg.Any<string>(),
                Arg.Any<FeedEntryDto>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await sut.RecordLeadChangeAsync(
            gameId,
            newLeaderId,
            "New Leader",
            oldLeaderId,
            "Old Leader",
            DateTimeOffset.UtcNow.AddDays(-1));

        await feedRepository.Received(1).AppendAsync(
            Arg.Is<FeedEntry>(entry =>
                entry.Type == FeedEventType.LeadChange
                && entry.ActorPlayerId == newLeaderId
                && entry.TargetPlayerId == oldLeaderId
                && entry.Text.Contains("New Leader", StringComparison.Ordinal)
                && entry.Text.Contains("Old Leader", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(entry.TextNl)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordTagDenied_WhenAppendFails_DoesNotNotifyOrThrow()
    {
        feedRepository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Redis is unavailable.")));

        var exception = await Record.ExceptionAsync(() => sut.RecordTagDeniedAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Target",
            DateTimeOffset.UtcNow));

        Assert.Null(exception);
        await gameEventNotifier.DidNotReceive().FeedUpdatedAsync(
            Arg.Any<string>(),
            Arg.Any<FeedEntryDto>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPageAsync_MapsEntriesAndDetectsAnOlderEntry()
    {
        var gameId = Guid.NewGuid();
        var entries = new[]
        {
            CreateEntry(gameId, "0003-c", "newest", "nieuwste"),
            CreateEntry(gameId, "0002-b", "middle"),
            CreateEntry(gameId, "0001-a", "older")
        };
        feedRepository.GetPageAsync(gameId, "cursor", 3, Arg.Any<CancellationToken>())
            .Returns(entries);

        var page = await sut.GetPageAsync(gameId, "cursor", 2);

        Assert.True(page.HasMore);
        Assert.Equal(["0003-c", "0002-b"], page.Entries.Select(entry => entry.Id));
        Assert.Equal(["newest", "middle"], page.Entries.Select(entry => entry.Text));
        Assert.Equal(["nieuwste", null], page.Entries.Select(entry => entry.TextNl));
        await feedRepository.Received(1).GetPageAsync(gameId, "cursor", 3, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordDevEntries_GeneratesMonotonicIdsAndFallbackNames()
    {
        var gameId = Guid.NewGuid();
        var entries = new List<FeedEntry>();
        feedRepository
            .When(repository => repository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>()))
            .Do(call => entries.Add(call.Arg<FeedEntry>()));

        var count = await sut.RecordDevEntriesAsync(
            gameId,
            DateTimeOffset.UtcNow.AddDays(-1),
            [],
            [],
            10);

        Assert.Equal(10, count);
        Assert.Equal(10, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Contains("Player", entry.Text, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(entry.TextNl));
        });
        Assert.Equal(
            entries.Select(entry => entry.Id).OrderBy(id => id, StringComparer.Ordinal),
            entries.Select(entry => entry.Id));
        Assert.Equal(
            entries.Select(entry => entry.CreatedAt).OrderBy(createdAt => createdAt),
            entries.Select(entry => entry.CreatedAt));
    }

    [Fact]
    public async Task RecordDevEntries_CapsCountAtMaximum()
    {
        feedRepository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var count = await sut.RecordDevEntriesAsync(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddDays(-1),
            [],
            [],
            FeedService.MaximumDevSeedCount + 50);

        Assert.Equal(FeedService.MaximumDevSeedCount, count);
        await feedRepository.Received(FeedService.MaximumDevSeedCount)
            .AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>());
    }

    private static FeedEntry CreateEntry(Guid gameId, string id, string text, string? textNl = null) =>
        new(
            id,
            gameId,
            FeedEventType.TagConfirmed,
            text,
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            Guid.NewGuid(),
            textNl);

    [Fact]
    public async Task RecordBadgeAwarded_AppendsAndNotifiesBadgeEntry()
    {
        var gameId = Guid.NewGuid();
        var hunterId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        feedRepository.AppendAsync(Arg.Any<FeedEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        gameEventNotifier.FeedUpdatedAsync(
                Arg.Any<string>(),
                Arg.Any<FeedEntryDto>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await sut.RecordBadgeAwardedAsync(
            gameId,
            BadgeType.Feud,
            hunterId,
            "Hunter",
            targetId,
            "Target",
            DateTimeOffset.UtcNow.AddDays(-1));

        await feedRepository.Received(1).AppendAsync(
            Arg.Is<FeedEntry>(entry =>
                entry.GameId == gameId
                && entry.Type == FeedEventType.BadgeAwarded
                && entry.ActorPlayerId == hunterId
                && entry.TargetPlayerId == targetId
                && entry.Text.Contains("Feud", StringComparison.Ordinal)
                && entry.Text.Contains("Hunter", StringComparison.Ordinal)
                && entry.Text.Contains("Target", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(entry.TextNl)),
            Arg.Any<CancellationToken>());
        await gameEventNotifier.Received(1).FeedUpdatedAsync(
            gameId.ToString(),
            Arg.Is<FeedEntryDto>(entry => entry.Type == FeedEventType.BadgeAwarded),
            Arg.Any<CancellationToken>());
    }
}
