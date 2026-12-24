using System.ComponentModel.DataAnnotations;

namespace RealtimeChat.Infrastructure.Redis;

public sealed class PresenceOptions
{
    public const string Section = "Presence";

    /// <summary>How often a server confirms which guests are connected to it.</summary>
    [Range(1, 60)]
    public int HeartbeatSeconds { get; init; } = 5;

    /// <summary>How long a guest can be disconnected before their chat ends.</summary>
    [Range(2, 600)]
    public int GraceSeconds { get; init; } = 20;
}
