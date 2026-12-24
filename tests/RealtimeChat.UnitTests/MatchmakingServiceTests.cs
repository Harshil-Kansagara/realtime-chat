using Microsoft.Extensions.Logging.Abstractions;
using RealtimeChat.Application;
using RealtimeChat.Domain;

namespace RealtimeChat.UnitTests;

public class MatchmakingServiceTests
{
    private readonly Guest _asha = Guest.Create("Asha", ["music", "chess"], DateTimeOffset.UtcNow);
    private readonly Guest _ravi = Guest.Create("Ravi", ["chess"], DateTimeOffset.UtcNow);
    private readonly FakeStore _store = new();
    private readonly FakeWaitingGuests _waiting = new();
    private readonly FakeNotifier _notifier = new();
    private readonly MatchmakingService _service;

    public MatchmakingServiceTests()
    {
        _store.Guests.AddRange([_asha, _ravi]);
        _service = new MatchmakingService(
            _store, _waiting, _notifier, TimeProvider.System, NullLogger<MatchmakingService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task First_guest_waits() =>
        Assert.Null((await _service.JoinAsync(_asha.Id, Ct)).Room);

    [Fact]
    public async Task Each_guest_sees_the_other_and_what_they_share()
    {
        _waiting.Partners.Enqueue(_ravi.Id);

        var result = await _service.JoinAsync(_asha.Id, Ct);

        Assert.Equal("Ravi", result.Room!.PartnerName);
        Assert.Equal(["chess"], result.Room.SharedInterests);
        var (notified, view) = Assert.Single(_notifier.Matches);
        Assert.Equal(_ravi.Id, notified);
        Assert.Equal("Asha", view.PartnerName);
    }

    [Fact]
    public async Task Joining_again_returns_the_open_room()
    {
        var room = Room.Start(_asha.Id, _ravi.Id, DateTimeOffset.UtcNow);
        _store.Rooms.Add(room);

        Assert.Equal(room.Id, (await _service.JoinAsync(_asha.Id, Ct)).Room!.Id);
        Assert.Empty(_notifier.Matches);
    }

    [Fact]
    public async Task Partner_goes_back_to_the_queue_if_the_room_cannot_be_saved()
    {
        _waiting.Partners.Enqueue(_ravi.Id);
        _store.FailOnAddRoom = true;

        await Assert.ThrowsAsync<IOException>(() => _service.JoinAsync(_asha.Id, Ct));

        Assert.Equal([_ravi.Id], _waiting.Requeued);
    }

    private sealed class FakeStore : IChatStore
    {
        public List<Guest> Guests { get; } = [];
        public List<Room> Rooms { get; } = [];
        public bool FailOnAddRoom { get; set; }

        public Task<Guest?> FindGuestAsync(Guid guestId, CancellationToken ct) =>
            Task.FromResult(Guests.SingleOrDefault(g => g.Id == guestId));

        public Task<Room?> FindActiveRoomAsync(Guid guestId, CancellationToken ct) =>
            Task.FromResult(Rooms.SingleOrDefault(r => r.Members.Any(m => m.GuestId == guestId)));

        public Task<bool> TryAddRoomAsync(Room room, CancellationToken ct)
        {
            if (FailOnAddRoom)
            {
                throw new IOException("Database is down.");
            }

            Rooms.Add(room);
            return Task.FromResult(true);
        }

        public Task AddGuestAsync(Guest guest, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryEndRoomAsync(Guid roomId, RoomEndReason reason, DateTimeOffset now, CancellationToken ct) => throw new NotSupportedException();
        public Task<(Message Message, bool IsNew)> AddMessageAsync(Message message, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Message>?> GetMessagesAsync(Guid roomId, Guid guestId, long? before, int limit, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeWaitingGuests : IWaitingGuests
    {
        public Queue<Guid> Partners { get; } = new();
        public List<Guid> Requeued { get; } = [];

        public Task<Guid?> MatchOrEnqueueAsync(Guid guestId, IReadOnlyCollection<string> interests) =>
            Task.FromResult<Guid?>(Partners.TryDequeue(out var partner) ? partner : null);

        public Task EnqueueAsync(Guid guestId, IReadOnlyCollection<string> interests)
        {
            Requeued.Add(guestId);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(Guid guestId) => Task.CompletedTask;
    }

    private sealed class FakeNotifier : IChatNotifier
    {
        public List<(Guid GuestId, RoomView Room)> Matches { get; } = [];

        public Task MatchedAsync(Guid guestId, RoomView room)
        {
            Matches.Add((guestId, room));
            return Task.CompletedTask;
        }

        public Task MessageReceivedAsync(IReadOnlyCollection<Guid> guestIds, MessageView message) => Task.CompletedTask;
        public Task PartnerTypingAsync(Guid guestId, Guid roomId) => Task.CompletedTask;
        public Task RoomEndedAsync(IReadOnlyCollection<Guid> guestIds, Guid roomId, RoomEndReason reason) => Task.CompletedTask;
    }
}
