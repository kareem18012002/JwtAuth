using System.ComponentModel.DataAnnotations;
using Mafia.Api.Domain;

namespace Mafia.Api.Contracts;

public sealed record GuestLoginRequest([Required, StringLength(18, MinimumLength = 2)] string DisplayName);
public sealed record GoogleLoginRequest([Required] string IdToken);
public sealed record RefreshRequest([Required] string RefreshToken);
public sealed record UpdateProfileRequest([Required, StringLength(18, MinimumLength = 2)] string DisplayName, string? AvatarUrl);
public sealed record CreateRoomRequest(int MaxPlayers = 8, int MafiaCount = 1, int DoctorCount = 1, int DetectiveCount = 1, int NightSeconds = 30, int DaySeconds = 180, int VotingSeconds = 60);
public sealed record JoinRoomRequest(string? DisplayName = null);
public sealed record TargetActionRequest(Guid TargetUserId);
public sealed record VoteRequest(Guid? TargetUserId);
public sealed record PresenceRequest(bool IsConnected);
public sealed record SendMessageRequest(string Text, ChatChannel Channel = ChatChannel.Public);

public sealed record ProfileResponse(Guid UserId, string DisplayName, string? AvatarUrl, DateTimeOffset CreatedAt);
public sealed record PlayerResponse(Guid UserId, string DisplayName, bool IsHost, bool IsConnected, bool IsAlive);
public sealed record RoomSettingsResponse(int MafiaCount, int DoctorCount, int DetectiveCount, int NightSeconds, int DaySeconds, int VotingSeconds);
public sealed record RoomResponse(string Code, Guid HostUserId, RoomSettingsResponse Settings, RoomPhase Phase, int Round, DateTimeOffset CreatedAt, DateTimeOffset? DeadlineAt, string? WinningSide);
public sealed record RoomDetailsResponse(RoomResponse Room, IReadOnlyList<PlayerResponse> Players);
public sealed record GameStateResponse(RoomResponse Room, IReadOnlyList<PlayerResponse> Players, PlayerRole? YourRole, bool IsAlive, Guid? YourNightResultTarget, bool? YourLastInvestigationResult, Guid? YourVote, IReadOnlyList<PlayerResponse> YourMafiaTeammates);
public sealed record ResultPlayerResponse(Guid UserId, string DisplayName, PlayerRole Role, bool IsAlive);
public sealed record GameResultResponse(RoomResponse Room, IReadOnlyList<ResultPlayerResponse> Players);
public sealed record ChatMessageResponse(Guid Id, Guid SenderId, string SenderName, string Text, ChatChannel Channel, int Round, RoomPhase Phase, DateTimeOffset SentAt);
public sealed record ApiError(string Code, string Message);
