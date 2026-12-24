using Microsoft.EntityFrameworkCore;
using RealtimeChat.Domain;

namespace RealtimeChat.Infrastructure.Persistence;

public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    public const string OneActiveRoomIndex = "ux_room_members_one_active_room";
    public const string MessageRetryIndex = "ux_messages_retry";

    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RoomMember> RoomMembers => Set<RoomMember>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Guest>(b =>
        {
            b.ToTable("guests");
            b.Property(g => g.Id).ValueGeneratedNever();
            b.Property(g => g.DisplayName).HasMaxLength(Guest.MaxNameLength);
            b.Property(g => g.Interests);
        });

        modelBuilder.Entity<Room>(b =>
        {
            b.ToTable("rooms");
            b.Property(r => r.Id).ValueGeneratedNever();
            b.Property(r => r.StartedAt);
            b.HasMany(r => r.Members).WithOne().HasForeignKey(m => m.RoomId);
        });

        modelBuilder.Entity<RoomMember>(b =>
        {
            b.ToTable("room_members");
            b.HasKey(m => new { m.RoomId, m.GuestId });
            b.HasOne<Guest>().WithMany().HasForeignKey(m => m.GuestId);

            // The database, not application code, guarantees one active room per guest.
            b.HasIndex(m => m.GuestId)
                .IsUnique()
                .HasFilter("\"LeftAt\" IS NULL")
                .HasDatabaseName(OneActiveRoomIndex);
        });

        modelBuilder.Entity<Message>(b =>
        {
            b.ToTable("messages");
            b.Property(m => m.Id).UseIdentityAlwaysColumn();
            b.Property(m => m.Text).HasMaxLength(Message.MaxLength);
            b.HasOne<RoomMember>().WithMany().HasForeignKey(m => new { m.RoomId, m.SenderId });
            b.HasIndex(m => new { m.RoomId, m.Id });
            b.HasIndex(m => new { m.RoomId, m.SenderId, m.ClientMessageId })
                .IsUnique()
                .HasDatabaseName(MessageRetryIndex);
        });
    }
}
