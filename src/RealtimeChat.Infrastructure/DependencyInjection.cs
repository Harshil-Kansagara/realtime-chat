using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RealtimeChat.Application;
using RealtimeChat.Infrastructure.Persistence;
using RealtimeChat.Infrastructure.Redis;
using StackExchange.Redis;

namespace RealtimeChat.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = Required(configuration, "Postgres");
        var redis = Required(configuration, "Redis");

        services.AddDbContext<ChatDbContext>(o => o.UseNpgsql(postgres));
        services.AddScoped<IChatStore, EfChatStore>();

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(RedisSettings(redis)));
        services.AddSingleton<IWaitingGuests, RedisWaitingGuests>();
        services.AddSingleton<IPresence, RedisPresence>();
        services.AddOptions<PresenceOptions>()
            .BindConfiguration(PresenceOptions.Section)
            .ValidateDataAnnotations()
            .Validate(
                o => o.GraceSeconds >= 2 * o.HeartbeatSeconds,
                "Presence:GraceSeconds must be at least twice Presence:HeartbeatSeconds.")
            .ValidateOnStart();

        // The backplane carries messages between guests who are connected to different servers.
        services.AddSignalR().AddStackExchangeRedis(o =>
        {
            o.Configuration = RedisSettings(redis);
            o.Configuration.ChannelPrefix = RedisChannel.Literal("chat");
        });

        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres")
            .AddCheck<RedisHealthCheck>("redis");

        return services;
    }

    private static ConfigurationOptions RedisSettings(string connectionString)
    {
        var settings = ConfigurationOptions.Parse(connectionString);
        settings.AbortOnConnectFail = false;
        return settings;
    }

    private static string Required(IConfiguration configuration, string name) =>
        configuration.GetConnectionString(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Set the connection string ConnectionStrings:{name}.");
}
