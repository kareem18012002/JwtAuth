using JwtAuth.Domain.Game;

namespace JwtAuth.Domain.Entities;

public sealed class GameState
{
    private readonly List<GamePlayer> _players = new();
    private readonly Dictionary<Guid, Guid> _nightActions = new();
    private readonly Dictionary<Guid, Guid> _votes = new();

    internal GameState(Guid id, string roomCode, string hostUserId, int maxPlayers, DateTime createdAtUtc)
    {
        Id = id;
        RoomCode = roomCode;
        HostUserId = hostUserId;
        MaxPlayers = maxPlayers;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; }
    public string RoomCode { get; }
    public string HostUserId { get; internal set; }
    public int MaxPlayers { get; }
    public GamePhase Phase { get; internal set; } = GamePhase.Lobby;
    public int Round { get; internal set; }
    public DateTime CreatedAtUtc { get; }
    public DateTime? StartedAtUtc { get; internal set; }
    public DateTime? EndedAtUtc { get; internal set; }
    public GameTeam? WinnerTeam { get; internal set; }
    public Guid? PreviousDoctorTargetId { get; internal set; }
    public IReadOnlyCollection<GamePlayer> Players => _players.AsReadOnly();

    internal List<GamePlayer> MutablePlayers => _players;
    internal Dictionary<Guid, Guid> NightActions => _nightActions;
    internal Dictionary<Guid, Guid> Votes => _votes;
}
