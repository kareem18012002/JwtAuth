using JwtAuth.Domain.Entities;
using JwtAuth.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace JwtAuth.Infrastructure.Persistence;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<GameRecord> Games => Set<GameRecord>();
    public DbSet<GamePlayerRecord> GamePlayers => Set<GamePlayerRecord>();
    public DbSet<GameEventRecord> GameEvents => Set<GameEventRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>().Property(user => user.FullName).HasMaxLength(120).IsRequired();
        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.Id);
            entity.Property(token => token.UserId).IsRequired().HasMaxLength(450);
            entity.Property(token => token.TokenHash).IsRequired().HasMaxLength(64);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GameRecord>(entity =>
        {
            entity.ToTable("Games");
            entity.HasKey(game => game.Id);
            entity.Property(game => game.RoomCode).HasMaxLength(6).IsRequired();
            entity.HasIndex(game => game.RoomCode);
            entity.HasIndex(game => game.EndedAtUtc);
            entity.HasOne(game => game.HostUser).WithMany().HasForeignKey(game => game.HostUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(game => game.Players).WithOne(player => player.Game).HasForeignKey(player => player.GameId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(game => game.Events).WithOne(gameEvent => gameEvent.Game).HasForeignKey(gameEvent => gameEvent.GameId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GamePlayerRecord>(entity =>
        {
            entity.ToTable("GamePlayers");
            entity.HasKey(player => player.Id);
            entity.HasIndex(player => player.GameId);
            entity.HasIndex(player => player.UserId);
            entity.HasIndex(player => new { player.UserId, player.GameId }).IsUnique();
            entity.HasOne(player => player.User).WithMany().HasForeignKey(player => player.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<GameEventRecord>(entity =>
        {
            entity.ToTable("GameEvents");
            entity.HasKey(gameEvent => gameEvent.Id);
            entity.Property(gameEvent => gameEvent.Type).HasMaxLength(64).IsRequired();
            entity.HasIndex(gameEvent => gameEvent.GameId);
            entity.HasIndex(gameEvent => new { gameEvent.GameId, gameEvent.Round, gameEvent.CreatedAtUtc });
            entity.HasOne(gameEvent => gameEvent.ActorPlayer).WithMany().HasForeignKey(gameEvent => gameEvent.ActorPlayerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(gameEvent => gameEvent.TargetPlayer).WithMany().HasForeignKey(gameEvent => gameEvent.TargetPlayerId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
