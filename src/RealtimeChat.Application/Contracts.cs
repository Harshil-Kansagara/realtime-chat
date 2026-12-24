using RealtimeChat.Domain;

namespace RealtimeChat.Application;

/// <summary>A room as one of its two guests sees it.</summary>
public sealed record RoomView(
    Guid Id,
    string PartnerName,
    IReadOnlyList<string> SharedInterests,
    DateTimeOffset StartedAt);

/// <summary><see cref="Room"/> is null while the guest is waiting for a partner.</summary>
public sealed record JoinResult(RoomView? Room);

public sealed record MessageView(
    long Id,
    Guid RoomId,
    Guid SenderId,
    Guid ClientMessageId,
    string Text,
    DateTimeOffset SentAt)
{
    public static MessageView From(Message m) =>
        new(m.Id, m.RoomId, m.SenderId, m.ClientMessageId, m.Text, m.SentAt);
}
