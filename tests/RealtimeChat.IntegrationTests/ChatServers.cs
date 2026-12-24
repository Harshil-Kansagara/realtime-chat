using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RealtimeChat.Api.Endpoints;
using RealtimeChat.Application;
using RealtimeChat.Domain;
using RealtimeChat.Infrastructure.Persistence;
using StackExchange.Redis;

[assembly: AssemblyFixture(typeof(RealtimeChat.IntegrationTests.ChatServers))]

namespace RealtimeChat.IntegrationTests;

/// <summary>
/// Two complete servers that share one PostgreSQL database and one Redis, as they would behind a load
/// balancer. Set TEST_POSTGRES and TEST_REDIS to point somewhere other than localhost.
/// </summary>
public sealed class ChatServers : IAsyncLifetime
{
    // Database 15 is cleared before every test, so it is kept away from the default database 0.
    private static readonly string Redis =
        (Environment.GetEnvironmentVariable("TEST_REDIS") ?? "localhost:6379") + ",defaultDatabase=15,allowAdmin=true";

    private readonly string _postgres = new NpgsqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable("TEST_POSTGRES") ?? "Host=localhost;Username=chat;Password=chat")
    {
        Database = $"chat_test_{Guid.NewGuid():N}",
    }.ConnectionString;

    public Server First { get; private set; } = null!;
    public Server Second { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        First = new Server(_postgres, Redis);
        await using (var scope = First.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database.MigrateAsync();
        }

        Second = new Server(_postgres, Redis);
        _ = Second.Services;
    }

    public async Task ResetAsync()
    {
        await First.Services.GetRequiredService<IConnectionMultiplexer>().GetServers()[0].FlushDatabaseAsync(15);
        await using var scope = First.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database
            .ExecuteSqlRawAsync("TRUNCATE guests, rooms, room_members, messages CASCADE");
    }

    public async ValueTask DisposeAsync()
    {
        await Second.DisposeAsync();
        await using (var scope = First.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database.EnsureDeletedAsync();
        }

        await First.DisposeAsync();
    }
}

public sealed class Server(string postgres, string redis) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", postgres);
        builder.UseSetting("ConnectionStrings:Redis", redis);
        builder.UseSetting("Jwt:Key", "integration-tests-only-signing-key-0123456789");
        builder.UseSetting("Presence:HeartbeatSeconds", "1");
        builder.UseSetting("Presence:GraceSeconds", "3");
        builder.UseSetting("RateLimits:GuestsPerMinute", "1000");
    }

    public async Task<GuestSession> CreateGuestAsync(string name, params string[] interests)
    {
        using var http = CreateClient();
        var response = await http.PostAsJsonAsync("/api/v1/guests", new { displayName = name, interests });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<GuestSession>())!;
    }

    public async Task<ChatClient> ConnectAsync(string name, params string[] interests) =>
        await ConnectAsync(await CreateGuestAsync(name, interests));

    public async Task<ChatClient> ConnectAsync(GuestSession session)
    {
        var client = new ChatClient(session, new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/chat", o =>
            {
                o.HttpMessageHandlerFactory = _ => base.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(session.AccessToken);
            })
            .Build());
        await client.Hub.StartAsync();
        return client;
    }
}

/// <summary>A connected guest that records every event it receives.</summary>
public sealed class ChatClient : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly Channel<RoomView> _matches = Channel.CreateUnbounded<RoomView>();
    private readonly Channel<MessageView> _messages = Channel.CreateUnbounded<MessageView>();
    private readonly Channel<RoomEndReason> _endings = Channel.CreateUnbounded<RoomEndReason>();

    public ChatClient(GuestSession session, HubConnection hub)
    {
        Session = session;
        Hub = hub;
        hub.On<RoomView>("Matched", r => _matches.Writer.TryWrite(r));
        hub.On<MessageView>("MessageReceived", m => _messages.Writer.TryWrite(m));
        hub.On<Guid, RoomEndReason>("RoomEnded", (_, reason) => _endings.Writer.TryWrite(reason));
    }

    public GuestSession Session { get; }
    public HubConnection Hub { get; }
    public int UnreadMessages => _messages.Reader.Count;

    public Task<JoinResult> JoinAsync() => Hub.InvokeAsync<JoinResult>("JoinQueue");

    public Task<MessageView> SendAsync(string text, Guid? id = null) =>
        Hub.InvokeAsync<MessageView>("SendMessage", id ?? Guid.NewGuid(), text);

    public Task<RoomView> NextMatchAsync() => NextAsync(_matches);
    public Task<MessageView> NextMessageAsync() => NextAsync(_messages);
    public Task<RoomEndReason> NextEndingAsync() => NextAsync(_endings);

    public ValueTask DisposeAsync() => Hub.DisposeAsync();

    private static async Task<T> NextAsync<T>(Channel<T> channel) =>
        await channel.Reader.ReadAsync().AsTask().WaitAsync(Timeout);
}
