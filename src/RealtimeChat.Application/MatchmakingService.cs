using Microsoft.Extensions.Logging;
using RealtimeChat.Domain;

namespace RealtimeChat.Application;

public sealed partial class MatchmakingService(
    IChatStore store,
    IWaitingGuests queue,
    IChatNotifier notifier,
    TimeProvider clock,
    ILogger<MatchmakingService> logger)
{
    private const int MaxAttempts = 5;

    /// <summary>Finds a partner, or leaves the guest waiting for one.</summary>
    public async Task<JoinResult> JoinAsync(Guid guestId, CancellationToken ct)
    {
        var guest = await GetGuestAsync(guestId, ct);

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            // Covers a page refresh or a second tab: go back to the room already open.
            if (await store.FindActiveRoomAsync(guestId, ct) is { } current)
            {
                return new JoinResult(await ViewForAsync(current, guest, ct));
            }

            if (await queue.MatchOrEnqueueAsync(guestId, guest.Interests) is not { } partnerId)
            {
                return new JoinResult(null);
            }

            if (await TryStartRoomAsync(guest, partnerId, ct) is { } view)
            {
                return new JoinResult(view);
            }
        }

        throw new ChatRuleException("Could not find a partner. Please try again.");
    }

    public Task LeaveQueueAsync(Guid guestId) => queue.RemoveAsync(guestId);

    public async Task<RoomView?> GetActiveRoomAsync(Guid guestId, CancellationToken ct)
    {
        var room = await store.FindActiveRoomAsync(guestId, ct);
        return room is null ? null : await ViewForAsync(room, await GetGuestAsync(guestId, ct), ct);
    }

    private async Task<RoomView?> TryStartRoomAsync(Guest guest, Guid partnerId, CancellationToken ct)
    {
        Guest? partner = null;
        try
        {
            partner = await store.FindGuestAsync(partnerId, ct);
            if (partner is null)
            {
                return null;
            }

            var room = Room.Start(guest.Id, partnerId, clock.GetUtcNow());
            if (!await store.TryAddRoomAsync(room, ct))
            {
                // One of the two is already in a room. If it is not the partner, they must keep waiting.
                if (await store.FindActiveRoomAsync(partnerId, ct) is null)
                {
                    await queue.EnqueueAsync(partnerId, partner.Interests);
                }

                return null;
            }

            LogRoomStarted(room.Id);
            await notifier.MatchedAsync(partnerId, View(room, partner, guest));
            return View(room, guest, partner);
        }
        catch (Exception ex) when (ex is not ChatRuleException)
        {
            // The partner has left the queue but may have no room. Put them back rather than strand them;
            // if the room was in fact created, joining returns it.
            LogMatchFailed(ex, partnerId);
            await queue.EnqueueAsync(partnerId, partner?.Interests ?? []);
            throw;
        }
    }

    private async Task<Guest> GetGuestAsync(Guid guestId, CancellationToken ct) =>
        await store.FindGuestAsync(guestId, ct)
        ?? throw new ChatRuleException("Your session has expired. Please start again.");

    private async Task<RoomView> ViewForAsync(Room room, Guest guest, CancellationToken ct) =>
        View(room, guest, await GetGuestAsync(room.PartnerOf(guest.Id), ct));

    private static RoomView View(Room room, Guest viewer, Guest partner) =>
        new(room.Id, partner.DisplayName, [.. viewer.Interests.Intersect(partner.Interests)], room.StartedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomId} started")]
    private partial void LogRoomStarted(Guid roomId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not start a room; guest {PartnerId} is back in the queue")]
    private partial void LogMatchFailed(Exception ex, Guid partnerId);
}
