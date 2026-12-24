using Microsoft.EntityFrameworkCore;
using Npgsql;
using RealtimeChat.Application;
using RealtimeChat.Domain;

namespace RealtimeChat.Infrastructure.Persistence;

public sealed class EfChatStore(ChatDbContext db) : IChatStore
{
    public async Task AddGuestAsync(Guest guest, CancellationToken ct)
    {
        db.Guests.Add(guest);
        await db.SaveChangesAsync(ct);
    }

    public Task<Guest?> FindGuestAsync(Guid guestId, CancellationToken ct) =>
        db.Guests.AsNoTracking().SingleOrDefaultAsync(g => g.Id == guestId, ct);

    public Task<Room?> FindActiveRoomAsync(Guid guestId, CancellationToken ct) =>
        db.Rooms.AsNoTracking()
            .Include(r => r.Members)
            .SingleOrDefaultAsync(r => r.Members.Any(m => m.GuestId == guestId && m.LeftAt == null), ct);

    public async Task<bool> TryAddRoomAsync(Room room, CancellationToken ct)
    {
        db.Rooms.Add(room);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (Violates(ex, ChatDbContext.OneActiveRoomIndex))
        {
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<bool> TryEndRoomAsync(
        Guid roomId, RoomEndReason reason, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Only one caller can flip EndedAt from null, so only one of them notifies the guests.
        var ended = await db.Rooms
            .Where(r => r.Id == roomId && r.EndedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.EndedAt, now).SetProperty(r => r.EndReason, reason), ct);
        if (ended == 0)
        {
            return false;
        }

        await db.RoomMembers
            .Where(m => m.RoomId == roomId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, now), ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<(Message Message, bool IsNew)> AddMessageAsync(Message message, CancellationToken ct)
    {
        db.Messages.Add(message);
        try
        {
            await db.SaveChangesAsync(ct);
            return (message, true);
        }
        catch (DbUpdateException ex) when (Violates(ex, ChatDbContext.MessageRetryIndex))
        {
            var stored = await db.Messages.AsNoTracking().SingleAsync(
                m => m.RoomId == message.RoomId
                    && m.SenderId == message.SenderId
                    && m.ClientMessageId == message.ClientMessageId,
                ct);
            return (stored, false);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<IReadOnlyList<Message>?> GetMessagesAsync(
        Guid roomId, Guid guestId, long? before, int limit, CancellationToken ct)
    {
        if (!await db.RoomMembers.AnyAsync(m => m.RoomId == roomId && m.GuestId == guestId, ct))
        {
            return null;
        }

        return await db.Messages.AsNoTracking()
            .Where(m => m.RoomId == roomId && (before == null || m.Id < before))
            .OrderByDescending(m => m.Id)
            .Take(limit)
            .ToListAsync(ct);
    }

    private static bool Violates(DbUpdateException ex, string index) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
        && pg.ConstraintName == index;
}
