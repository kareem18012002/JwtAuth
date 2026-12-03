using JwtAuth.Domain.Game;

namespace JwtAuth.Application.DTOs.Games;

public sealed record CreateRoomRequest(int? MaxPlayers = null, RoomDurationsRequest? Durations = null);
public sealed record RoomDurationsRequest(int? NightSeconds = null, int? DayResultsSeconds = null, int? DiscussionSeconds = null, int? VotingSeconds = null);
public sealed record JoinRoomRequest(string RoomCode);
public sealed record RoomPlayerDto(Guid PlayerId, string UserId, bool IsHost, DateTime JoinedAtUtc);
public sealed record RoomResponse(string RoomCode, string HostUserId, int MaxPlayers, GamePhase Phase, IReadOnlyList<RoomPlayerDto> Players);
public sealed record PlayerGameStatsDto(int GamesPlayed, int GamesWon, double WinRate, IReadOnlyDictionary<GameRole, RoleStatsDto> ByRole);
public sealed record RoleStatsDto(int GamesPlayed, int GamesWon, double WinRate);
public sealed record GameHistoryDto(Guid GameId, string RoomCode, GameTeam? WinnerTeam, GameRole Role, bool IsWinner, int RoundsPlayed, DateTime StartedAtUtc, DateTime EndedAtUtc);
