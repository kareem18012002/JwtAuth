using JwtAuth.Domain.Game;

namespace JwtAuth.Domain.Entities;

public sealed class GamePlayer
{
    internal GamePlayer(Guid id, string userId, DateTime joinedAtUtc)
    {
        Id = id;
        UserId = userId;
        JoinedAtUtc = joinedAtUtc;
    }

    public Guid Id { get; }
    public string UserId { get; }
    public DateTime JoinedAtUtc { get; }
    public GameRole? Role { get; internal set; }
    public bool IsAlive { get; internal set; } = true;
    public bool IsWinner { get; internal set; }
    public int? EliminatedInRound { get; internal set; }

    public GameTeam? Team => Role switch
    {
        GameRole.Mafia => GameTeam.Mafia,
        GameRole.Citizen or GameRole.Doctor or GameRole.Detective => GameTeam.Citizens,
        _ => null
    };
}
