using JwtAuth.Domain.Game;
using JwtAuth.Infrastructure.Identity;

namespace JwtAuth.Infrastructure.Persistence;

public sealed class GamePlayerRecord
{
    public Guid Id { get; set; }
    public Guid GameId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public GameRole Role { get; set; }
    public GameTeam Team { get; set; }
    public bool IsAlive { get; set; }
    public bool IsWinner { get; set; }
    public int? EliminatedInRound { get; set; }
    public GameRecord Game { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}
