using System.Globalization;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using HakwadagAssassinGame.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Integration.Redis;

public sealed class SafeTimeBlockNotificationBackgroundServiceTests : RedisTestBase
{
    [Fact]
    public async Task SweepAsync_UpcomingBlock_NotifiesActivePlayersOnceAndKeepsGoingAfterFailure()
    {
        var firstPlayerId = Guid.NewGuid();
        var secondPlayerId = Guid.NewGuid();
        var inactivePlayerId = Guid.NewGuid();
        var block = SafeTimeBlock.Create(
            DateTimeOffset.UtcNow.AddMinutes(10),
            DateTimeOffset.UtcNow.AddMinutes(70));
        var game = Game.Create(
            "Night Game",
            "NIGHT",
            DateTimeOffset.UtcNow.AddDays(1),
            10,
            100,
            safeTimeBlocks: [block]);
        game.Start();

        var gameRepository = Substitute.For<IGameRepository>();
        gameRepository.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Game> { game });
        var gamePlayerRepository = Substitute.For<IGamePlayerRepository>();
        var inactiveMembership = GamePlayer.Create(game.Id, inactivePlayerId);
        inactiveMembership.Deactivate();
        gamePlayerRepository.GetByGameIdAsync(game.Id, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer>
            {
                GamePlayer.Create(game.Id, firstPlayerId),
                GamePlayer.Create(game.Id, secondPlayerId),
                inactiveMembership
            });
        var pushNotificationService = Substitute.For<IPushNotificationService>();
        pushNotificationService.SendNotificationAsync(
                Arg.Any<Guid>(),
                Arg.Any<PushTemplate>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        pushNotificationService
            .When(service => service.SendNotificationAsync(
                firstPlayerId,
                Arg.Is<PushTemplate>(template =>
                    template.Key == "push.safeTimeStartingSoon"
                    && template.Url == $"/games/{game.Id}"),
                Arg.Any<CancellationToken>()))
            .Do(_ => throw new InvalidOperationException("Simulated push delivery failure."));

        using var provider = CreateProvider(gameRepository, gamePlayerRepository, pushNotificationService);
        var sut = CreateService(provider);

        await sut.SweepAsync(CancellationToken.None);
        await sut.SweepAsync(CancellationToken.None);

        var key = $"push:safeblock:notified:{game.Id}:{block.Id}";
        var ttl = Database.KeyTimeToLive(key);
        var startTime = block.StartTime.ToString("O", CultureInfo.InvariantCulture);

        Assert.NotNull(ttl);
        Assert.InRange(ttl.Value, TimeSpan.FromHours(23), TimeSpan.FromHours(24));
        await pushNotificationService.Received(1).SendNotificationAsync(
            firstPlayerId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.safeTimeStartingSoon"
                && template.Params != null
                && template.Params["gameName"] == game.Name
                && template.Params["startTime"] == startTime
                && template.FallbackTitle == "Safe time starting soon"
                && template.FallbackBody.Contains(startTime, StringComparison.Ordinal)
                && template.Url == $"/games/{game.Id}"),
            Arg.Any<CancellationToken>());
        await pushNotificationService.Received(1).SendNotificationAsync(
            secondPlayerId,
            Arg.Is<PushTemplate>(template =>
                template.Key == "push.safeTimeStartingSoon"
                && template.Params != null
                && template.Params["gameName"] == game.Name
                && template.Params["startTime"] == startTime
                && template.Url == $"/games/{game.Id}"),
            Arg.Any<CancellationToken>());
        await pushNotificationService.DidNotReceive().SendNotificationAsync(
            inactivePlayerId,
            Arg.Any<PushTemplate>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SweepAsync_NoActivePlayers_DoesNotClaimBlockOrSend()
    {
        var inactivePlayerId = Guid.NewGuid();
        var block = SafeTimeBlock.Create(
            DateTimeOffset.UtcNow.AddMinutes(10),
            DateTimeOffset.UtcNow.AddMinutes(70));
        var game = Game.Create(
            "Night Game",
            "NIGHT",
            DateTimeOffset.UtcNow.AddDays(1),
            10,
            100,
            safeTimeBlocks: [block]);
        game.Start();

        var gameRepository = Substitute.For<IGameRepository>();
        gameRepository.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Game> { game });
        var gamePlayerRepository = Substitute.For<IGamePlayerRepository>();
        var inactiveMembership = GamePlayer.Create(game.Id, inactivePlayerId);
        inactiveMembership.Deactivate();
        gamePlayerRepository.GetByGameIdAsync(game.Id, Arg.Any<CancellationToken>())
            .Returns(new List<GamePlayer> { inactiveMembership });
        var pushNotificationService = Substitute.For<IPushNotificationService>();

        using var provider = CreateProvider(gameRepository, gamePlayerRepository, pushNotificationService);
        var sut = CreateService(provider);

        await sut.SweepAsync(CancellationToken.None);

        var key = $"push:safeblock:notified:{game.Id}:{block.Id}";
        var value = await Database.StringGetAsync(key);

        Assert.True(value.IsNullOrEmpty);
        await pushNotificationService.DidNotReceive().SendNotificationAsync(
            Arg.Any<Guid>(),
            Arg.Any<PushTemplate>(),
            Arg.Any<CancellationToken>());
    }

    private ServiceProvider CreateProvider(
        IGameRepository gameRepository,
        IGamePlayerRepository gamePlayerRepository,
        IPushNotificationService pushNotificationService)
    {
        var services = new ServiceCollection();
        services.AddSingleton(gameRepository);
        services.AddSingleton(gamePlayerRepository);
        services.AddSingleton(pushNotificationService);
        return services.BuildServiceProvider();
    }

    private SafeTimeBlockNotificationBackgroundService CreateService(IServiceProvider provider) =>
        new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Multiplexer,
            NullLogger<SafeTimeBlockNotificationBackgroundService>.Instance);
}
