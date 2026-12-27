using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Interfaces;
using HakwadagAssassinGame.Infrastructure.Persistence.Redis;
using HakwadagAssassinGame.Infrastructure.Services;
using Lib.Net.Http.WebPush;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System.Net;
using System.Net.Sockets;

namespace HakwadagAssassinGame.Infrastructure;

/// <summary>Registers infrastructure services and Redis-backed implementations.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>Adds Redis persistence, services, and the game SignalR hub.</summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var redisConnectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";
        services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(redisConnectionString));

        services.AddScoped<IGameRepository, RedisGameRepository>();
        services.AddScoped<IPlayerRepository, RedisPlayerRepository>();
        services.AddScoped<IGamePlayerRepository, RedisGamePlayerRepository>();
        services.AddScoped<IAssignmentRepository, RedisAssignmentRepository>();
        services.AddScoped<ITagSubmissionRepository, RedisTagSubmissionRepository>();
        services.AddScoped<IFeedRepository, RedisFeedRepository>();
        services.AddScoped<IConditionLibrary, RedisConditionLibrary>();

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.Configure<PushVapidOptions>(configuration.GetSection(PushVapidOptions.SectionName));

        // When Networking:DisableIPv6 is enabled, Web Push delivery must not
        // depend on the HTTP connection pool's address selection: force IPv4
        // directly at the socket level via a connect callback.
        var pushClientBuilder = services.AddHttpClient("WebPush");
        if (configuration.GetValue<bool>("Networking:DisableIPv6"))
        {
            pushClientBuilder.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                ConnectCallback = IPv4OnlyConnectAsync,
            });
        }

        services.AddSingleton<PushServiceClient>(serviceProvider =>
            new PushServiceClient(
                serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("WebPush")));
        services.AddSingleton<IWebPushSender, WebPushSender>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IOtpService, RedisOtpService>();
        services.AddScoped<ITokenStore, RedisTokenStore>();
        services.AddScoped<IDevCounter, RedisDevCounter>();
        services.AddScoped<IInviteCodeGenerator, RandomInviteCodeGenerator>();
        services.AddScoped<IPushNotificationService, WebPushNotificationService>();
        services.AddScoped<IGameEventNotifier, GameEventNotifier>();

        services.AddSignalR();
        return services;
    }

    /// <summary>Connects over IPv4 only, so environments that forbid IPv6 outbound sockets keep working.</summary>
    private static async ValueTask<Stream> IPv4OnlyConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        var address = addresses.FirstOrDefault(candidate => candidate.AddressFamily == AddressFamily.InterNetwork)
            ?? throw new SocketException((int)SocketError.HostNotFound);

        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
        {
            NoDelay = true,
        };
        await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken);
        return new NetworkStream(socket, ownsSocket: true);
    }
}
