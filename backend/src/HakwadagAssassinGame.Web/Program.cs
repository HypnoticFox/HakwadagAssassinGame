using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Application.Interfaces;
using HakwadagAssassinGame.Infrastructure;
using HakwadagAssassinGame.Infrastructure.Services;
using HakwadagAssassinGame.Web.Middleware;
using HakwadagAssassinGame.Web.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Some environments (e.g. VPN setups) block every outbound IPv6 connect with
// WSAEACCES 10013, which broke Web Push delivery to fcm.googleapis.com. When
// Networking:DisableIPv6 is enabled, prefer IPv4 for all outbound connections
// (Kestrel's explicitly bound [::] listener is unaffected). Opt-in per
// environment: production can decide via Networking__DisableIPv6.
if (builder.Configuration.GetValue<bool>("Networking:DisableIPv6"))
{
    AppContext.SetSwitch("System.Net.DisableIPv6", true);
}

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IGameService, GameService>();
builder.Services.AddScoped<IAssignmentService, AssignmentService>();
builder.Services.AddScoped<ITagService, TagService>();
builder.Services.AddScoped<IFeedService, FeedService>();
builder.Services.AddScoped<ILeaderboardService, LeaderboardService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IDevSeedService, DevSeedService>();

builder.Services.AddHostedService<TagTimeoutBackgroundService>();
builder.Services.AddHostedService<AssignmentCooldownBackgroundService>();
builder.Services.AddHostedService<SafeTimeBlockNotificationBackgroundService>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173"];

// Support remote development via cloudflared: add the tunnel frontend URL if set.
var tunnelFrontendUrl = builder.Configuration["CLOUDFLARED_FRONTEND_URL"];
if (!string.IsNullOrWhiteSpace(tunnelFrontendUrl))
{
    allowedOrigins = allowedOrigins.Append(tunnelFrontendUrl).ToArray();
}

builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy.SetIsOriginAllowed(origin => allowedOrigins.Contains(origin))
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));

builder.Services.AddSignalR(options =>
{
    // Allow tokens to be passed via query string for WebSocket connections
    options.EnableDetailedErrors = true;
});

var app = builder.Build();

app.UseRouting();
app.UseWebSockets();
app.UseCors("Frontend");
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<AuthenticationMiddleware>();

app.MapEndpoints();

app.Run();

// Make the auto-generated Program class visible for test projects using WebApplicationFactory.
public partial class Program
{
}
