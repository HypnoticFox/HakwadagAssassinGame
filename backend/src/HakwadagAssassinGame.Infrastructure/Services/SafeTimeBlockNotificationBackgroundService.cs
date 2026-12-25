using System.Globalization;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace HakwadagAssassinGame.Infrastructure.Services;

/// <summary>Notifies active game players shortly before a safe-time block begins.</summary>
public sealed class SafeTimeBlockNotificationBackgroundService : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NotificationWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan NotificationDeduplicationTtl = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory scopeFactory;
    private readonly IDatabase database;
    private readonly ILogger<SafeTimeBlockNotificationBackgroundService> logger;

    /// <summary>Initializes the safe-time notification background service.</summary>
    public SafeTimeBlockNotificationBackgroundService(
        IServiceScopeFactory scopeFactory,
        IConnectionMultiplexer connectionMultiplexer,
        ILogger<SafeTimeBlockNotificationBackgroundService> logger)
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        ArgumentNullException.ThrowIfNull(connectionMultiplexer);
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        database = connectionMultiplexer.GetDatabase();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval);
        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Safe-time notification sweep failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task SweepAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        var gameRepository = provider.GetRequiredService<IGameRepository>();
        var gamePlayerRepository = provider.GetRequiredService<IGamePlayerRepository>();
        var pushNotificationService = provider.GetRequiredService<IPushNotificationService>();
        var games = await gameRepository.GetAllAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var windowEnd = now.Add(NotificationWindow);

        foreach (var game in games.Where(item => item.Status == GameStatus.Active))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var playerIds = (await gamePlayerRepository.GetByGameIdAsync(game.Id, cancellationToken))
                .Where(membership => membership.IsActive)
                .Select(membership => membership.PlayerId)
                .Distinct()
                .ToArray();
            if (playerIds.Length == 0)
            {
                continue;
            }

            foreach (var block in game.SafeTimeBlocks.Where(block =>
                         block.StartTime >= now && block.StartTime <= windowEnd))
            {
                var deduplicationKey = $"push:safeblock:notified:{game.Id}:{block.Id}";
                var claimed = await database.StringSetAsync(
                        deduplicationKey,
                        "1",
                        expiry: NotificationDeduplicationTtl,
                        when: When.NotExists)
                    .WaitAsync(cancellationToken);
                if (!claimed)
                {
                    continue;
                }

                var startTime = block.StartTime.ToString("O", CultureInfo.InvariantCulture);
                var template = new PushTemplate(
                    "push.safeTimeStartingSoon",
                    new Dictionary<string, string>
                    {
                        ["gameName"] = game.Name,
                        ["startTime"] = startTime
                    },
                    "Safe time starting soon",
                    $"Safe time for {game.Name} starts at {startTime}.",
                    $"/games/{game.Id}");
                await Task.WhenAll(playerIds.Select(playerId =>
                    SendNotificationSafelyAsync(
                        pushNotificationService,
                        playerId,
                        template,
                        cancellationToken)));
            }
        }
    }

    private async Task SendNotificationSafelyAsync(
        IPushNotificationService pushNotificationService,
        Guid playerId,
        PushTemplate template,
        CancellationToken cancellationToken)
    {
        try
        {
            await pushNotificationService.SendNotificationAsync(
                playerId,
                template,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Sending safe-time notification to player {PlayerId} failed.",
                playerId);
        }
    }
}
