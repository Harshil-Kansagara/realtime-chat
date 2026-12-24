namespace RealtimeChat.Domain;

public enum RoomEndReason
{
    Left = 1,
    Disconnected = 2,
}

/// <summary>A conversation between exactly two guests.</summary>
public sealed class Room
{
    private readonly List<RoomMember> _members = [];

    private Room(Guid id, DateTimeOffset startedAt)
    {
        Id = id;
        StartedAt = startedAt;
    }

    public Guid Id { get; private init; }
    public DateTimeOffset StartedAt { get; private init; }
    public DateTimeOffset? EndedAt { get; private set; }
    public RoomEndReason? EndReason { get; private set; }
    public IReadOnlyList<RoomMember> Members => _members;

    public static Room Start(Guid firstGuestId, Guid secondGuestId, DateTimeOffset now)
    {
        if (firstGuestId == secondGuestId)
        {
            throw new ArgumentException("A room needs two different guests.", nameof(secondGuestId));
        }

        var room = new Room(Guid.CreateVersion7(now), now);
        room._members.Add(new RoomMember(room.Id, firstGuestId));
        room._members.Add(new RoomMember(room.Id, secondGuestId));
        return room;
    }

    public Guid PartnerOf(Guid guestId) => _members.Single(m => m.GuestId != guestId).GuestId;
}

public sealed class RoomMember(Guid roomId, Guid guestId)
{
    public Guid RoomId { get; private init; } = roomId;
    public Guid GuestId { get; private init; } = guestId;

    /// <summary>Null while the guest is in the room. A guest can be in one room at a time.</summary>
    public DateTimeOffset? LeftAt { get; private set; }
}
