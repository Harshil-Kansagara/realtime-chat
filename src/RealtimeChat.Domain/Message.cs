namespace RealtimeChat.Domain;

public sealed class Message
{
    public const int MaxLength = 1000;

    private Message(Guid roomId, Guid senderId, Guid clientMessageId, string text, DateTimeOffset sentAt)
    {
        RoomId = roomId;
        SenderId = senderId;
        ClientMessageId = clientMessageId;
        Text = text;
        SentAt = sentAt;
    }

    /// <summary>Assigned by the database. Orders messages and serves as the paging cursor.</summary>
    public long Id { get; private init; }
    public Guid RoomId { get; private init; }
    public Guid SenderId { get; private init; }

    /// <summary>Chosen by the client, so a retry after a dropped connection is not stored twice.</summary>
    public Guid ClientMessageId { get; private init; }
    public string Text { get; private init; }
    public DateTimeOffset SentAt { get; private init; }

    public static Message Create(Guid roomId, Guid senderId, Guid clientMessageId, string? text, DateTimeOffset now)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ChatRuleException("Write a message first.");
        }

        if (trimmed.Length > MaxLength)
        {
            throw new ChatRuleException($"Keep messages to {MaxLength} characters or fewer.");
        }

        if (clientMessageId == Guid.Empty)
        {
            throw new ChatRuleException("The message has no ID.");
        }

        return new Message(roomId, senderId, clientMessageId, trimmed, now);
    }
}
