using RealtimeChat.Domain;

namespace RealtimeChat.Application;

/// <summary>Durable data: guests, rooms and messages.</summary>
public interface IChatStore
{
    Task AddGuestAsync(Guest guest, CancellationToken ct);
    Task<Guest?> FindGuestAsync(Guid guestId, CancellationToken ct);
    Task<Room?> FindActiveRoomAsync(Guid guestId, CancellationToken ct);

    /// <returns>False if either guest is already in a room.</returns>
    Task<bool> TryAddRoomAsync(Room room, CancellationToken ct);

    /// <returns>False if the room had already ended.</returns>
    Task<bool> TryEndRoomAsync(Guid roomId, RoomEndReason reason, DateTimeOffset now, CancellationToken ct);

    /// <summary>Stores a message, or returns the stored one if this is a retry.</summary>
    Task<(Message Message, bool IsNew)> AddMessageAsync(Message message, CancellationToken ct);

    /// <returns>Newest first, or null if the guest was never in the room.</returns>
    Task<IReadOnlyList<Message>?> GetMessagesAsync(
        Guid roomId, Guid guestId, long? before, int limit, CancellationToken ct);
}

/// <summary>Guests waiting for a partner. Shared by all servers.</summary>
public interface IWaitingGuests
{
    /// <summary>
    /// Atomically takes a waiting partner out of the queue, or puts this guest in it.
    /// </summary>
    /// <returns>The partner, or null if the guest is now waiting.</returns>
    Task<Guid?> MatchOrEnqueueAsync(Guid guestId, IReadOnlyCollection<string> interests);

    Task EnqueueAsync(Guid guestId, IReadOnlyCollection<string> interests);
    Task RemoveAsync(Guid guestId);
}

/// <summary>When each guest was last connected to any server.</summary>
public interface IPresence
{
    Task TouchAsync(IReadOnlyCollection<Guid> guestIds);
    Task<IReadOnlyList<Guid>> GetExpiredAsync();

    /// <summary>Forgets a guest unless they came back in the meantime.</summary>
    Task ForgetIfExpiredAsync(Guid guestId);
}

/// <summary>Pushes events to every connection of a guest, on any server.</summary>
public interface IChatNotifier
{
    Task MatchedAsync(Guid guestId, RoomView room);
    Task MessageReceivedAsync(IReadOnlyCollection<Guid> guestIds, MessageView message);
    Task PartnerTypingAsync(Guid guestId, Guid roomId);
    Task RoomEndedAsync(IReadOnlyCollection<Guid> guestIds, Guid roomId, RoomEndReason reason);
}
