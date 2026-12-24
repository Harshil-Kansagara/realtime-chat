using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using RealtimeChat.Api.Endpoints;
using RealtimeChat.Application;
using RealtimeChat.Domain;

namespace RealtimeChat.IntegrationTests;

public sealed class ChatTests(ChatServers servers) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await servers.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Guests_on_different_servers_can_chat()
    {
        await using var asha = await servers.First.ConnectAsync("Asha", "music");
        await using var ravi = await servers.Second.ConnectAsync("Ravi", "music");

        Assert.Null((await asha.JoinAsync()).Room);
        var room = (await ravi.JoinAsync()).Room!;
        Assert.Equal(room.Id, (await asha.NextMatchAsync()).Id);

        await asha.SendAsync("Hello from the first server");
        Assert.Equal("Hello from the first server", (await ravi.NextMessageAsync()).Text);

        await ravi.Hub.InvokeAsync("LeaveRoom", Ct);
        Assert.Equal(RoomEndReason.Left, await asha.NextEndingAsync());
    }

    [Fact]
    public async Task Forty_guests_joining_at_once_make_twenty_rooms()
    {
        var guests = await Task.WhenAll(Enumerable.Range(0, 40)
            .Select(i => (i % 2 == 0 ? servers.First : servers.Second).ConnectAsync($"Guest {i}", "music")));

        await Task.WhenAll(guests.Select(g => g.JoinAsync()));

        var rooms = await Task.WhenAll(guests.Select(g => g.Hub.InvokeAsync<RoomView?>("GetActiveRoom", Ct)));
        Assert.All(rooms, r => Assert.NotNull(r));
        Assert.All(rooms.GroupBy(r => r!.Id), pair => Assert.Equal(2, pair.Count()));
        await Task.WhenAll(guests.Select(g => g.DisposeAsync().AsTask()));
    }

    [Fact]
    public async Task A_shared_interest_beats_a_longer_wait()
    {
        await using var first = await servers.First.ConnectAsync("Waited longest", "chess");
        await using var second = await servers.First.ConnectAsync("Likes music", "music");
        await using var third = await servers.First.ConnectAsync("Asha", "music");
        await first.JoinAsync();

        // Both would match at once, so the second is queued without looking for a partner.
        var queue = servers.First.Services.GetRequiredService<IWaitingGuests>();
        await queue.EnqueueAsync(second.Session.GuestId, second.Session.Interests);

        Assert.Equal("Likes music", (await third.JoinAsync()).Room!.PartnerName);
    }

    [Fact]
    public async Task A_guest_who_left_the_queue_is_not_matched()
    {
        await using var left = await servers.First.ConnectAsync("Left", "music");
        await using var asha = await servers.First.ConnectAsync("Asha", "music");
        await left.JoinAsync();
        await left.Hub.InvokeAsync("LeaveQueue", Ct);

        Assert.Null((await asha.JoinAsync()).Room);
    }

    [Fact]
    public async Task A_retried_message_is_stored_and_delivered_once()
    {
        var (asha, ravi, _) = await StartChatAsync();
        await using var a = asha;
        await using var r = ravi;
        var id = Guid.NewGuid();

        var sent = await asha.SendAsync("Only once", id);
        var retried = await asha.SendAsync("Only once", id);
        await asha.SendAsync("Next");

        Assert.Equal(sent.Id, retried.Id);
        Assert.Equal("Only once", (await ravi.NextMessageAsync()).Text);
        Assert.Equal("Next", (await ravi.NextMessageAsync()).Text);
        Assert.Equal(0, ravi.UnreadMessages);
    }

    [Fact]
    public async Task A_short_disconnect_keeps_the_chat()
    {
        var (asha, ravi, room) = await StartChatAsync();
        await using var r = ravi;
        await asha.DisposeAsync();

        await using var back = await servers.Second.ConnectAsync(asha.Session);

        Assert.Equal(room.Id, (await back.Hub.InvokeAsync<RoomView?>("GetActiveRoom", Ct))!.Id);
        await ravi.SendAsync("Welcome back");
        Assert.Equal("Welcome back", (await back.NextMessageAsync()).Text);
    }

    [Fact]
    public async Task A_long_disconnect_ends_the_chat()
    {
        var (asha, ravi, _) = await StartChatAsync();
        await using var r = ravi;

        await asha.DisposeAsync();

        Assert.Equal(RoomEndReason.Disconnected, await ravi.NextEndingAsync());
        await Assert.ThrowsAsync<HubException>(() => ravi.SendAsync("Anyone there?"));
    }

    [Fact]
    public async Task History_is_paged_and_private_to_the_room()
    {
        var (asha, ravi, room) = await StartChatAsync();
        await using var a = asha;
        await using var r = ravi;
        await asha.SendAsync("one");
        await ravi.SendAsync("two");
        await asha.SendAsync("three");
        var url = $"/api/v1/rooms/{room.Id}/messages?limit=2";

        var newest = await GetPageAsync(asha.Session, url);
        Assert.Equal(["three", "two"], newest.Messages.Select(m => m.Text));
        var older = await GetPageAsync(asha.Session, $"{url}&before={newest.NextBefore}");
        Assert.Equal(["one"], older.Messages.Select(m => m.Text));
        Assert.Null(older.NextBefore);

        var stranger = await servers.First.CreateGuestAsync("Stranger");
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(stranger, url)).StatusCode);
    }

    [Fact]
    public async Task The_hub_refuses_connections_without_a_valid_token()
    {
        var session = await servers.First.CreateGuestAsync("Asha");
        var forged = session with { AccessToken = session.AccessToken[..^8] + "AAAAAAAA" };

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => servers.First.ConnectAsync(forged));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [Fact]
    public async Task Flooding_the_hub_is_limited()
    {
        var (asha, ravi, _) = await StartChatAsync();
        await using var a = asha;
        await using var r = ravi;

        var error = await Assert.ThrowsAsync<HubException>(
            () => Task.WhenAll(Enumerable.Range(0, 60).Select(i => asha.SendAsync($"spam {i}"))));

        Assert.Contains("too fast", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bad_name_is_explained()
    {
        using var http = servers.First.CreateClient();

        var response = await http.PostAsJsonAsync("/api/v1/guests", new { displayName = " " }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Choose a name", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ready_when_PostgreSQL_and_Redis_respond()
    {
        using var http = servers.First.CreateClient();
        Assert.Equal("Healthy", await http.GetStringAsync("/health/ready", Ct));
    }

    private async Task<(ChatClient Asha, ChatClient Ravi, RoomView Room)> StartChatAsync()
    {
        var asha = await servers.First.ConnectAsync("Asha", "music");
        var ravi = await servers.Second.ConnectAsync("Ravi", "music");
        await asha.JoinAsync();
        return (asha, ravi, (await ravi.JoinAsync()).Room!);
    }

    private async Task<HttpResponseMessage> GetAsync(GuestSession session, string url)
    {
        using var http = servers.First.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return await http.GetAsync(url, Ct);
    }

    private async Task<MessagePage> GetPageAsync(GuestSession session, string url) =>
        (await (await GetAsync(session, url)).Content.ReadFromJsonAsync<MessagePage>(Ct))!;
}
