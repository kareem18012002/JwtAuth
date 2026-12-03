using JwtAuth.Domain.Game;

namespace JwtAuth.Infrastructure.Persistence;

public sealed class GameEventRecord
{
    public Guid Id { get; set; }
    public Guid GameId { get; set; }
    public int Round { get; set; }
    public GamePhase Phase { get; set; }
    public string Type { get; set; } = string.Empty;
    public Guid ActorPlayerId { get; set; }
    public Guid? TargetPlayerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public GameRecord Game { get; set; } = null!;
    public GamePlayerRecord ActorPlayer { get; set; } = null!;
    public GamePlayerRecord? TargetPlayer { get; set; }
}
