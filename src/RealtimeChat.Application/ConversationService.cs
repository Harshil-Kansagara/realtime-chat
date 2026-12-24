using Microsoft.Extensions.Logging;
using RealtimeChat.Domain;

namespace RealtimeChat.Application;

public sealed partial class ConversationService(
    IChatStore store,
    IChatNotifier notifier,
    TimeProvider clock,
    ILogger<ConversationService> logger)
{
    public async Task<MessageView> SendAsync(Guid guestId, Guid clientMessageId, string? text, CancellationToken ct)
    {
        var room = await GetActiveRoomAsync(guestId, ct);
        var draft = Message.Create(room.Id, guestId, clientMessageId, text, clock.GetUtcNow());
        var (message, isNew) = await store.AddMessageAsync(draft, ct);
        var view = MessageView.From(message);

        if (isNew)
        {
            // The sender is included so their other tabs stay in step.
            await notifier.MessageReceivedAsync([.. room.Members.Select(m => m.GuestId)], view);
        }

        return view;
    }

    public async Task NotifyTypingAsync(Guid guestId, CancellationToken ct)
    {
        if (await store.FindActiveRoomAsync(guestId, ct) is { } room)
        {
            await notifier.PartnerTypingAsync(room.PartnerOf(guestId), room.Id);
        }
    }

    /// <summary>Ends the guest's room. Safe to call twice or from several servers at once.</summary>
    public async Task LeaveAsync(Guid guestId, RoomEndReason reason, CancellationToken ct)
    {
        if (await store.FindActiveRoomAsync(guestId, ct) is not { } room
            || !await store.TryEndRoomAsync(room.Id, reason, clock.GetUtcNow(), ct))
        {
            return;
        }

        LogRoomEnded(room.Id, reason);
        await notifier.RoomEndedAsync([.. room.Members.Select(m => m.GuestId)], room.Id, reason);
    }

    private async Task<Room> GetActiveRoomAsync(Guid guestId, CancellationToken ct) =>
        await store.FindActiveRoomAsync(guestId, ct)
        ?? throw new ChatRuleException("This chat has ended.");

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomId} ended: {Reason}")]
    private partial void LogRoomEnded(Guid roomId, RoomEndReason reason);
}
