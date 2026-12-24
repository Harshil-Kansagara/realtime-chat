using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using RealtimeChat.Api.Auth;
using RealtimeChat.Application;
using RealtimeChat.Domain;

namespace RealtimeChat.Api.Endpoints;

public sealed record CreateGuestRequest(string? DisplayName, string[]? Interests);

public sealed record GuestSession(Guid GuestId, string DisplayName, IReadOnlyList<string> Interests, string AccessToken);

/// <summary>Pass <see cref="NextBefore"/> as <c>before</c> to read older messages. Null on the last page.</summary>
public sealed record MessagePage(IReadOnlyList<MessageView> Messages, long? NextBefore);

public static class ChatEndpoints
{
    public const string GuestRateLimit = "create-guest";
    private const int MaxPageSize = 100;

    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1");
        api.MapPost("/guests", CreateGuest)
            .WithSummary("Start an anonymous session")
            .RequireRateLimiting(GuestRateLimit);
        api.MapGet("/rooms/{roomId:guid}/messages", GetMessages)
            .WithSummary("Read the messages of a room you were in, newest first")
            .RequireAuthorization();
    }

    private static async Task<Results<Ok<GuestSession>, ProblemHttpResult>> CreateGuest(
        CreateGuestRequest request, IChatStore store, TokenIssuer tokens, TimeProvider clock, CancellationToken ct)
    {
        Guest guest;
        try
        {
            guest = Guest.Create(request.DisplayName, request.Interests, clock.GetUtcNow());
        }
        catch (ChatRuleException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        await store.AddGuestAsync(guest, ct);
        return TypedResults.Ok(new GuestSession(guest.Id, guest.DisplayName, guest.Interests, tokens.Issue(guest)));
    }

    private static async Task<Results<Ok<MessagePage>, NotFound>> GetMessages(
        Guid roomId, ClaimsPrincipal user, IChatStore store, CancellationToken ct, long? before = null, int limit = 50)
    {
        limit = Math.Clamp(limit, 1, MaxPageSize);
        var messages = await store.GetMessagesAsync(roomId, user.GuestId(), before, limit, ct);

        // Same answer for "no such room" and "not your room", so room IDs cannot be probed.
        return messages is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new MessagePage(
                [.. messages.Select(MessageView.From)],
                messages.Count == limit ? messages[^1].Id : null));
    }
}
