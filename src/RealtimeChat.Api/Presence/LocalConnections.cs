namespace RealtimeChat.Api.Presence;

/// <summary>How many connections each guest has to this server.</summary>
public sealed class LocalConnections
{
    private readonly Dictionary<Guid, int> _counts = [];
    private readonly Lock _lock = new();

    public void Add(Guid guestId)
    {
        lock (_lock)
        {
            _counts[guestId] = _counts.GetValueOrDefault(guestId) + 1;
        }
    }

    public void Remove(Guid guestId)
    {
        lock (_lock)
        {
            if (_counts.TryGetValue(guestId, out var count) && count > 1)
            {
                _counts[guestId] = count - 1;
            }
            else
            {
                _counts.Remove(guestId);
            }
        }
    }

    public Guid[] Snapshot()
    {
        lock (_lock)
        {
            return [.. _counts.Keys];
        }
    }
}
