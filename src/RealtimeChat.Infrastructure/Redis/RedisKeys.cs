using StackExchange.Redis;

namespace RealtimeChat.Infrastructure.Redis;

/// <summary>The shared {chat} tag keeps every key on one node of a Redis cluster, as the scripts need.</summary>
internal static class RedisKeys
{
    public static readonly RedisKey Waiting = "{chat}:waiting";
    public static readonly RedisKey Queue = "{chat}:queue";
    public static readonly RedisKey Presence = "{chat}:presence";
    public const string InterestPrefix = "{chat}:queue:";
}
