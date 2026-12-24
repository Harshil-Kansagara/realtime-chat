using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RealtimeChat.Api.Auth;
using RealtimeChat.Api.Presence;
using RealtimeChat.Application;
using RealtimeChat.Domain;

namespace RealtimeChat.Api.Hubs;

/// <summary>Events the server sends to a browser.</summary>
public interface IChatClient
{
    Task Matched(RoomView room);
    Task MessageReceived(MessageView message);
    Task PartnerTyping(Guid roomId);
    Task RoomEnded(Guid roomId, RoomEndReason reason);
}

/// <summary>
/// Calls a browser can make. The guest always comes from the signed token, never from an argument,
/// so nobody can act as someone else.
/// </summary>
[Authorize]
public sealed class ChatHub(
    MatchmakingService matchmaking,
    ConversationService conversations,
    LocalConnections connections,
    IPresence presence) : Hub<IChatClient>
{
    public const string Path = "/hubs/chat";
    private const string QueuedKey = "queued";

    private Guid GuestId => Context.User!.GuestId();

    public override async Task OnConnectedAsync()
    {
        connections.Add(GuestId);
        await presence.TouchAsync([GuestId]);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(GuestId);

        // Stop matching a closed tab. An open chat is kept: the guest has a grace period to reconnect.
        if (Context.Items.ContainsKey(QueuedKey))
        {
            await matchmaking.LeaveQueueAsync(GuestId);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public Task<RoomView?> GetActiveRoom() => matchmaking.GetActiveRoomAsync(GuestId, Context.ConnectionAborted);

    public async Task<JoinResult> JoinQueue()
    {
        Context.Items[QueuedKey] = true;
        return await matchmaking.JoinAsync(GuestId, Context.ConnectionAborted);
    }

    public Task LeaveQueue()
    {
        Context.Items.Remove(QueuedKey);
        return matchmaking.LeaveQueueAsync(GuestId);
    }

    public Task<MessageView> SendMessage(Guid clientMessageId, string text) =>
        conversations.SendAsync(GuestId, clientMessageId, text, Context.ConnectionAborted);

    public Task Typing() => conversations.NotifyTypingAsync(GuestId, Context.ConnectionAborted);

    public Task LeaveRoom() => conversations.LeaveAsync(GuestId, RoomEndReason.Left, CancellationToken.None);
}
