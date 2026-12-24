using Microsoft.Extensions.Options;
using RealtimeChat.Application;
using StackExchange.Redis;

namespace RealtimeChat.Infrastructure.Redis;

/// <summary>
/// A sorted set of guests scored by when they were last connected. Times come from Redis, so the
/// servers' clocks do not have to agree.
/// </summary>
public sealed class RedisPresence(IConnectionMultiplexer redis, IOptions<PresenceOptions> options) : IPresence
{
    private const string TouchScript = """
        local now = redis.call('TIME')[1]
        for _, id in ipairs(ARGV) do redis.call('ZADD', KEYS[1], now, id) end
        """;

    private const string ExpiredScript = """
        local cutoff = tonumber(redis.call('TIME')[1]) - tonumber(ARGV[1])
        return redis.call('ZRANGE', KEYS[1], '-inf', '(' .. cutoff, 'BYSCORE', 'LIMIT', 0, 100)
        """;

    private const string ForgetScript = """
        local seen = redis.call('ZSCORE', KEYS[1], ARGV[2])
        local cutoff = tonumber(redis.call('TIME')[1]) - tonumber(ARGV[1])
        if seen and tonumber(seen) < cutoff then return redis.call('ZREM', KEYS[1], ARGV[2]) end
        return 0
        """;

    private static readonly RedisKey[] Keys = [RedisKeys.Presence];

    public async Task TouchAsync(IReadOnlyCollection<Guid> guestIds)
    {
        // Lua limits how many arguments a script takes.
        foreach (var batch in guestIds.Chunk(1000))
        {
            await redis.GetDatabase().ScriptEvaluateAsync(
                TouchScript, Keys, [.. batch.Select(id => (RedisValue)id.ToString())]);
        }
    }

    public async Task<IReadOnlyList<Guid>> GetExpiredAsync()
    {
        var result = await redis.GetDatabase().ScriptEvaluateAsync(ExpiredScript, Keys, [options.Value.GraceSeconds]);
        return [.. ((string[])result!).Select(Guid.Parse)];
    }

    public Task ForgetIfExpiredAsync(Guid guestId) =>
        redis.GetDatabase().ScriptEvaluateAsync(ForgetScript, Keys, [options.Value.GraceSeconds, guestId.ToString()]);
}
