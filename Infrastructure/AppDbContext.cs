using Mafia.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Mafia.Api.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();
    public DbSet<GameRoom> Rooms => Set<GameRoom>();
    public DbSet<RoomMember> RoomMembers => Set<RoomMember>();
    public DbSet<GameAction> Actions => Set<GameAction>();
    public DbSet<Ballot> Ballots => Set<Ballot>();
    public DbSet<ChatMessage> Messages => Set<ChatMessage>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        // Store UTC instants as integers so SQLite can safely compare and order timestamps.
        var utcInstant = new ValueConverter<DateTimeOffset, long>(
            value => value.ToUnixTimeMilliseconds(),
            value => DateTimeOffset.FromUnixTimeMilliseconds(value));
        foreach (var property in model.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties())
                     .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(DateTimeOffset)))
            property.SetValueConverter(utcInstant);

        model.Entity<Player>().HasIndex(x => x.GoogleSubject).IsUnique();
        model.Entity<RefreshSession>().HasIndex(x => x.TokenHash).IsUnique();
        model.Entity<GameRoom>().HasIndex(x => x.Code).IsUnique();
        model.Entity<GameRoom>().HasIndex(x => x.CreatedAt);
        model.Entity<RoomMember>().HasKey(x => new { x.RoomId, x.PlayerId });
        model.Entity<RoomMember>().HasOne(x => x.Room).WithMany(x => x.Members).HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<RoomMember>().HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<GameAction>().HasIndex(x => new { x.RoomId, x.Round, x.ActorId, x.Kind }).IsUnique();
        model.Entity<Ballot>().HasIndex(x => new { x.RoomId, x.Round, x.VoterId }).IsUnique();
        model.Entity<ChatMessage>().HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId);
        model.Entity<ChatMessage>().HasIndex(x => new { x.RoomId, x.SentAt });
    }
}
