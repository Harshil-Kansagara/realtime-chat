using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using RealtimeChat.Domain;

namespace RealtimeChat.Api.Hubs;

/// <summary>Limits how fast a guest can call the hub, and turns broken rules into readable errors.</summary>
internal sealed class ChatHubFilter : IHubFilter, IDisposable
{
    // Per server. ASP.NET Core's own rate limiter covers HTTP requests, not calls inside a connection.
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        guest => RateLimitPartition.GetTokenBucketLimiter(guest, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = 20,
            TokensPerPeriod = 5,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        }));

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        using var lease = _limiter.AttemptAcquire(invocationContext.Context.UserIdentifier ?? "");
        if (!lease.IsAcquired)
        {
            throw new HubException("You are sending too fast. Wait a moment.");
        }

        try
        {
            return await next(invocationContext);
        }
        catch (ChatRuleException ex)
        {
            throw new HubException(ex.Message);
        }
    }

    public void Dispose() => _limiter.Dispose();
}
