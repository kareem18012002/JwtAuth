using System.ComponentModel.DataAnnotations;

namespace Mafia.Api.Domain;

public enum RoomPhase { Lobby, Night, Day, Voting, Finished }
public enum PlayerRole { Mafia, Citizen, Doctor, Detective }
public enum ActionKind { MafiaTarget, DoctorProtect, DetectiveInvestigate }
public enum ChatChannel { Public, Mafia }

public sealed class Player
{
    [Key] public Guid Id { get; set; }
    [MaxLength(120)] public string? GoogleSubject { get; set; }
    [MaxLength(30)] public required string DisplayName { get; set; }
    [MaxLength(500)] public string? AvatarUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RefreshSession
{
    [Key] public Guid Id { get; set; }
    public Guid PlayerId { get; set; }
    [MaxLength(64)] public required string TokenHash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class GameRoom
{
    [Key] public Guid Id { get; set; }
    [MaxLength(4)] public required string Code { get; set; }
    public Guid HostPlayerId { get; set; }
    public RoomPhase Phase { get; set; } = RoomPhase.Lobby;
    public int MaxPlayers { get; set; } = 8;
    public int MafiaCount { get; set; } = 1;
    public int DoctorCount { get; set; } = 1;
    public int DetectiveCount { get; set; } = 1;
    public int NightSeconds { get; set; } = 30;
    public int DaySeconds { get; set; } = 180;
    public int VotingSeconds { get; set; } = 60;
    public int Round { get; set; }
    public Guid? WinnerTeam { get; set; }
    public string? WinningSide { get; set; }
    public DateTimeOffset? DeadlineAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<RoomMember> Members { get; set; } = new List<RoomMember>();
}

public sealed class RoomMember
{
    public Guid RoomId { get; set; }
    public Guid PlayerId { get; set; }
    public bool IsHost { get; set; }
    public bool IsConnected { get; set; } = true;
    public bool IsAlive { get; set; } = true;
    public PlayerRole? Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public GameRoom? Room { get; set; }
    public Player? Player { get; set; }
}

public sealed class GameAction
{
    [Key] public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public Guid ActorId { get; set; }
    public Guid TargetId { get; set; }
    public ActionKind Kind { get; set; }
    public int Round { get; set; }
    public bool? InvestigatedAsMafia { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Ballot
{
    [Key] public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public Guid VoterId { get; set; }
    public Guid? TargetId { get; set; }
    public int Round { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ChatMessage
{
    [Key] public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public Guid SenderId { get; set; }
    public int Round { get; set; }
    public RoomPhase Phase { get; set; }
    public ChatChannel Channel { get; set; }
    [MaxLength(500)] public required string Text { get; set; }
    public DateTimeOffset SentAt { get; set; } = DateTimeOffset.UtcNow;
    public Player? Sender { get; set; }
}
