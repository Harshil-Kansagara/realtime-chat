using System.Reflection;
using Microsoft.Extensions.Options;
using RealtimeChat.Application;
using StackExchange.Redis;

namespace RealtimeChat.Infrastructure.Redis;

public sealed class RedisWaitingGuests(IConnectionMultiplexer redis, IOptions<PresenceOptions> options) : IWaitingGuests
{
    private static readonly string MatchScript = LoadScript("match.lua");
    private static readonly string RemoveScript = LoadScript("remove.lua");

    public async Task<Guid?> MatchOrEnqueueAsync(Guid guestId, IReadOnlyCollection<string> interests)
    {
        var partner = await RunMatchAsync(guestId, interests, findPartner: true);
        return partner.IsNull ? null : Guid.Parse((string)partner!);
    }

    public Task EnqueueAsync(Guid guestId, IReadOnlyCollection<string> interests) =>
        RunMatchAsync(guestId, interests, findPartner: false);

    public Task RemoveAsync(Guid guestId) =>
        redis.GetDatabase().ScriptEvaluateAsync(
            RemoveScript,
            [RedisKeys.Waiting, RedisKeys.Queue],
            [guestId.ToString(), RedisKeys.InterestPrefix]);

    private Task<RedisResult> RunMatchAsync(Guid guestId, IReadOnlyCollection<string> interests, bool findPartner) =>
        redis.GetDatabase().ScriptEvaluateAsync(
            MatchScript,
            [RedisKeys.Waiting, RedisKeys.Queue, RedisKeys.Presence],
            [
                guestId.ToString(),
                RedisKeys.InterestPrefix,
                options.Value.GraceSeconds,
                findPartner ? "1" : "0",
                .. interests.Select(i => (RedisValue)i),
            ]);

    private static string LoadScript(string name)
    {
        using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream($"RealtimeChat.Infrastructure.Redis.Scripts.{name}")
            ?? throw new InvalidOperationException($"Script {name} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
