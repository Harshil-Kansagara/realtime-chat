using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RealtimeChat.Api.Auth;
using RealtimeChat.Api.Endpoints;
using RealtimeChat.Api.Hubs;
using RealtimeChat.Api.Presence;
using RealtimeChat.Application;
using RealtimeChat.Infrastructure;
using RealtimeChat.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
var guestsPerMinute = builder.Configuration.GetValue("RateLimits:GuestsPerMinute", 10);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddGuestAuth();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<MatchmakingService>();
builder.Services.AddScoped<ConversationService>();
builder.Services.AddSingleton<IChatNotifier, SignalRNotifier>();
builder.Services.AddSingleton<LocalConnections>();
builder.Services.AddSingleton<ChatHubFilter>();
builder.Services.AddHostedService<PresenceWorker>();
builder.Services.Configure<HubOptions>(o =>
{
    o.AddFilter<ChatHubFilter>();
    o.MaximumReceiveMessageSize = 16 * 1024;
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(ChatEndpoints.GuestRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = guestsPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapChatEndpoints();
app.MapHub<ChatHub>(ChatHub.Path, o => o.CloseOnAuthenticationExpiration = true);

// Live: the process responds. Ready: PostgreSQL and Redis do too.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");

await app.RunAsync();

/// <summary>Visible to the integration tests.</summary>
public partial class Program;
