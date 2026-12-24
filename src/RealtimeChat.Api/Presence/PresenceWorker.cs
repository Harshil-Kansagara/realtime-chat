using Microsoft.Extensions.Options;
using RealtimeChat.Application;
using RealtimeChat.Domain;
using RealtimeChat.Infrastructure.Redis;

namespace RealtimeChat.Api.Presence;

/// <summary>
/// Reports who is connected here, then ends the chats of guests no server has reported lately.
/// A closed laptop and a crashed server look the same, so both are handled the same way.
/// </summary>
public sealed partial class PresenceWorker(
    LocalConnections connections,
    IPresence presence,
    IWaitingGuests queue,
    IServiceScopeFactory scopes,
    IOptions<PresenceOptions> options,
    ILogger<PresenceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.HeartbeatSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await presence.TouchAsync(connections.Snapshot());
                foreach (var guestId in await presence.GetExpiredAsync())
                {
                    await EndChatsOfAsync(guestId, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }
        }
    }

    private async Task EndChatsOfAsync(Guid guestId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await queue.RemoveAsync(guestId);
        await scope.ServiceProvider.GetRequiredService<ConversationService>()
            .LeaveAsync(guestId, RoomEndReason.Disconnected, ct);

        // Forgotten last, so if this server stops halfway another one finishes the job.
        await presence.ForgetIfExpiredAsync(guestId);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Presence check failed; retrying at the next heartbeat")]
    private partial void LogFailed(Exception ex);
}
