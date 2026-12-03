using JwtAuth.Domain.Game;

namespace JwtAuth.API.Games;

public sealed record GamePlayerView(Guid PlayerId, bool IsAlive, GameRole? Role = null);
public sealed record GameStateSync(string RoomCode, GamePhase Phase, int Round, DateTime? PhaseEndsAtUtc, GamePlayerView Me, IReadOnlyList<GamePlayerView> Players, IReadOnlyList<Guid> MafiaTeammateIds);
public sealed record PhaseChangedEvent(GamePhase Phase, int Round, DateTime PhaseEndsAtUtc);
public sealed record NightResultEvent(Guid? EliminatedPlayerId, GameRole? RevealedRole);
public sealed record ChatMessageEvent(string UserId, string FullName, string Text, DateTime CreatedAtUtc, bool IsDeadChat, bool IsMafiaChat);
public sealed record VoteUpdatedEvent(IReadOnlyDictionary<Guid, int> Tallies, IReadOnlyList<Guid> VotedPlayerIds);
public sealed record GameEndedEvent(GameTeam WinnerTeam, IReadOnlyList<Guid> WinningPlayerIds, IReadOnlyDictionary<Guid, GameRole> Roles);
public sealed record GameErrorDto(string Code, string Message);
