using JwtAuth.Domain.Game;
using JwtAuth.Infrastructure.Identity;

namespace JwtAuth.Infrastructure.Persistence;

public sealed class GameRecord
{
    public Guid Id { get; set; }
    public string RoomCode { get; set; } = string.Empty;
    public string HostUserId { get; set; } = string.Empty;
    public GameStatus Status { get; set; }
    public GameTeam? WinnerTeam { get; set; }
    public int RoundsPlayed { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime EndedAtUtc { get; set; }
    public ApplicationUser HostUser { get; set; } = null!;
    public ICollection<GamePlayerRecord> Players { get; set; } = new List<GamePlayerRecord>();
    public ICollection<GameEventRecord> Events { get; set; } = new List<GameEventRecord>();
}

public enum GameStatus
{
    Completed
}
