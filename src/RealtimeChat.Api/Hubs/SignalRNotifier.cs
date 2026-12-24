using Microsoft.AspNetCore.SignalR;
using RealtimeChat.Application;
using RealtimeChat.Domain;

namespace RealtimeChat.Api.Hubs;

internal sealed class SignalRNotifier(IHubContext<ChatHub, IChatClient> hub) : IChatNotifier
{
    public Task MatchedAsync(Guid guestId, RoomView room) => User(guestId).Matched(room);

    public Task MessageReceivedAsync(IReadOnlyCollection<Guid> guestIds, MessageView message) =>
        Users(guestIds).MessageReceived(message);

    public Task PartnerTypingAsync(Guid guestId, Guid roomId) => User(guestId).PartnerTyping(roomId);

    public Task RoomEndedAsync(IReadOnlyCollection<Guid> guestIds, Guid roomId, RoomEndReason reason) =>
        Users(guestIds).RoomEnded(roomId, reason);

    private IChatClient User(Guid guestId) => hub.Clients.User(guestId.ToString());

    private IChatClient Users(IReadOnlyCollection<Guid> guestIds) =>
        hub.Clients.Users([.. guestIds.Select(id => id.ToString())]);
}
