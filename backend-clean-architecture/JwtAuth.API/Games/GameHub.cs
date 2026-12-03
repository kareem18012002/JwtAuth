using System.Collections.Concurrent;
using System.Security.Claims;
using JwtAuth.Application.Configuration;
using JwtAuth.Application.DTOs.Games;
using JwtAuth.Application.Services;
using JwtAuth.Domain.Entities;
using JwtAuth.Domain.Game;
using JwtAuth.Infrastructure.Identity;
using JwtAuth.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Identity;

namespace JwtAuth.API.Games;

[Authorize]
public sealed class GameHub(
    GameRoomRegistry rooms,
    GameOptions options,
    GameConnectionTracker connections,
    GamePersistenceService persistence,
    UserManager<ApplicationUser> users,
    ILogger<GameHub> logger) : Hub
{
    private static readonly ConcurrentDictionary<string, Queue<DateTime>> ChatTimesByUser = new(StringComparer.Ordinal);

    public static string RoomGroup(string code) => $"room:{code.ToUpperInvariant()}";
    public static string AliveGroup(string code) => $"room:{code.ToUpperInvariant()}:alive";
    public static string MafiaGroup(string code) => $"room:{code.ToUpperInvariant()}:mafia";
    public static string DeadGroup(string code) => $"room:{code.ToUpperInvariant()}:dead";

    public override Task OnConnectedAsync()
    {
        var userId = CurrentUserId();
        connections.Connected(userId, Context.ConnectionId);
        return base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var roomCode = connections.RoomForConnection(Context.ConnectionId);
        var userId = connections.Disconnected(Context.ConnectionId);
        if (userId is not null && roomCode is not null && connections.ConnectionsForUserInRoom(userId, roomCode).Count == 0)
        {
            var room = rooms.Find(roomCode);
            if (room is not null)
            {
                lock (room.SyncRoot)
                {
                    room.DisconnectedUsers.Add(userId);
                    room.DisconnectedAtByUser[userId] = connections.DisconnectedAt(userId) ?? DateTime.UtcNow;
                }
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task JoinRoom(string roomCode)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            lock (room.SyncRoot)
            {
                FindPlayer(room.Game, userId);
                room.DisconnectedUsers.Remove(userId);
                room.DisconnectedAtByUser.Remove(userId);
            }

            connections.JoinedRoom(Context.ConnectionId, room.Game.RoomCode);
            await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(room.Game.RoomCode));
            var player = room.Game.Players.Single(candidate => candidate.UserId == userId);
            await Groups.AddToGroupAsync(Context.ConnectionId, player.IsAlive ? AliveGroup(room.Game.RoomCode) : DeadGroup(room.Game.RoomCode));
            if (player.IsAlive && player.Role == GameRole.Mafia)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, MafiaGroup(room.Game.RoomCode));
            }

            await Clients.Caller.SendAsync("StateSync", BuildStateSync(room.Game, player, room));
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    public async Task LeaveRoom(string roomCode)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            var leftLobby = false;
            lock (room.SyncRoot)
            {
                _ = FindPlayer(room.Game, userId);
                if (room.Game.Phase == GamePhase.Lobby)
                {
                    GameEngine.LeaveLobby(room.Game, userId);
                    leftLobby = true;
                    if (room.Game.Players.Count == 0)
                    {
                        rooms.Remove(room.Game.RoomCode);
                    }
                }
                else if (room.Game.Phase != GamePhase.Ended &&
                         connections.ConnectionsForUserInRoom(userId, room.Game.RoomCode).Count <= 1)
                {
                    room.DisconnectedUsers.Add(userId);
                    room.DisconnectedAtByUser[userId] = DateTime.UtcNow;
                }
            }
            if (leftLobby)
            {
                await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("PlayerLeft", new { userId });
            }

            connections.LeftRoom(Context.ConnectionId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, RoomGroup(room.Game.RoomCode));
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, AliveGroup(room.Game.RoomCode));
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, MafiaGroup(room.Game.RoomCode));
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, DeadGroup(room.Game.RoomCode));
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    public async Task StartGame(string roomCode)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            lock (room.SyncRoot)
            {
                GameEngine.StartGame(room.Game, userId, options.ToRoleDistribution());
                room.PhaseStartedAtUtc = DateTime.UtcNow;
                AddEvent(room, "GameStarted", room.Game.Players.Single(player => player.UserId == userId).Id, null);
            }

            foreach (var player in room.Game.Players)
            {
                foreach (var connectionId in connections.ConnectionsForUser(player.UserId))
                {
                    if (player.Role == GameRole.Mafia)
                    {
                        await Groups.AddToGroupAsync(connectionId, MafiaGroup(room.Game.RoomCode));
                    }
                    await Clients.Client(connectionId).SendAsync("GameStarted", new
                    {
                        roomCode = room.Game.RoomCode,
                        round = room.Game.Round,
                        phase = room.Game.Phase,
                        role = player.Role,
                        team = player.Team,
                        mafiaTeammateIds = player.Role == GameRole.Mafia
                            ? room.Game.Players.Where(other => other.Role == GameRole.Mafia && other.Id != player.Id).Select(other => other.Id).ToArray()
                            : Array.Empty<Guid>()
                    });
                }
            }

            await BroadcastPhaseChangedAsync(room);
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    public async Task SubmitNightAction(string roomCode, Guid targetPlayerId)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            NightActionResult result;
            lock (room.SyncRoot)
            {
                var actor = FindPlayer(room.Game, userId);
                result = GameEngine.SubmitNightAction(room.Game, actor.Id, targetPlayerId, options.PreventConsecutiveDoctorProtection);
                AddEvent(room, "NightAction", actor.Id, targetPlayerId);
            }

            if (result.TargetIsMafia.HasValue)
            {
                await Clients.Caller.SendAsync("DetectiveResult", new { targetPlayerId, isMafia = result.TargetIsMafia.Value });
            }
            if (result.AllActionsSubmitted)
            {
                await ResolveNightAsync(room);
            }
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    public async Task CastVote(string roomCode, Guid targetPlayerId)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            bool allVoted;
            lock (room.SyncRoot)
            {
                var voter = FindPlayer(room.Game, userId);
                GameEngine.CastVote(room.Game, voter.Id, targetPlayerId);
                AddEvent(room, "VoteCast", voter.Id, targetPlayerId);
                allVoted = GameEngine.AreAllLivingPlayersVoted(room.Game);
            }

            await BroadcastVoteUpdatedAsync(room, userId);
            if (allVoted)
            {
                await ResolveVoteAsync(room);
            }
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    public async Task RemoveVote(string roomCode)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            lock (room.SyncRoot)
            {
                var player = FindPlayer(room.Game, userId);
                GameEngine.RemoveVote(room.Game, player.Id);
            }
            await BroadcastVoteUpdatedAsync(room, userId);
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    public async Task SendChatMessage(string roomCode, string text)
    {
        try
        {
            var userId = CurrentUserId();
            var room = FindRoom(roomCode);
            if (string.IsNullOrWhiteSpace(text) || text.Trim().Length > options.ChatMaximumLength)
            {
                throw new GameRuleException("invalid_chat_message", $"Chat message must contain 1 to {options.ChatMaximumLength} characters.");
            }

            if (!TryConsumeChatAllowance(userId))
            {
                throw new GameRuleException("chat_rate_limited", "You are sending messages too quickly.");
            }

            var player = FindPlayer(room.Game, userId);
            var isDeadChat = !player.IsAlive;
            var isMafiaChat = player.IsAlive && player.Role == GameRole.Mafia;
            if (room.Game.Phase == GamePhase.Lobby || room.Game.Phase == GamePhase.Ended)
            {
                throw new GameRuleException("chat_unavailable", "Chat is not available in this game phase.");
            }
            if (player.IsAlive && !isMafiaChat && room.Game.Phase != GamePhase.DayDiscussion)
            {
                throw new GameRuleException("chat_unavailable", "Living Citizens can chat only during Day Discussion.");
            }

            var user = await users.FindByIdAsync(userId);
            var message = new ChatMessageEvent(userId, user?.FullName ?? "Player", text.Trim(), DateTime.UtcNow, isDeadChat, isMafiaChat);
            var destination = isDeadChat ? DeadGroup(room.Game.RoomCode) : isMafiaChat ? MafiaGroup(room.Game.RoomCode) : AliveGroup(room.Game.RoomCode);
            await Clients.Group(destination).SendAsync("ChatMessage", message);
        }
        catch (GameRuleException exception)
        {
            await SendErrorAsync(exception);
        }
    }

    private async Task ResolveNightAsync(GameRoomEntry room)
    {
        NightResolution result;
        lock (room.SyncRoot)
        {
            if (room.Game.Phase != GamePhase.Night)
            {
                return;
            }
            result = GameEngine.ResolveNight(room.Game, options.RevealEliminatedRole, DateTime.UtcNow);
            room.PhaseStartedAtUtc = DateTime.UtcNow;
            if (result.EliminatedPlayerId is Guid eliminatedId)
            {
                var eliminated = room.Game.Players.Single(player => player.Id == eliminatedId);
                AddEvent(room, "PlayerEliminated", eliminated.Id, null);
            }
        }

        await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("NightResult", new NightResultEvent(result.EliminatedPlayerId, result.RevealedRole));
        if (result.EliminatedPlayerId is Guid eliminatedPlayerId)
        {
            await MovePlayerToDeadGroupAsync(room, eliminatedPlayerId);
            await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("PlayerEliminated", new { playerId = eliminatedPlayerId });
        }

        if (result.GameEnded)
        {
            await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("GameEnded", GamePhaseTimerService.BuildEndedEvent(room.Game));
            await PersistCompletedGameAsync(room);
        }
        else
        {
            await BroadcastPhaseChangedAsync(room);
        }
    }

    private async Task ResolveVoteAsync(GameRoomEntry room)
    {
        VoteResolution result;
        lock (room.SyncRoot)
        {
            if (room.Game.Phase != GamePhase.Voting)
            {
                return;
            }
            result = GameEngine.ResolveVoting(room.Game, DateTime.UtcNow);
            room.PhaseStartedAtUtc = DateTime.UtcNow;
            if (result.EliminatedPlayerId is Guid eliminatedId)
            {
                AddEvent(room, "PlayerEliminatedByVote", eliminatedId, null);
            }
        }

        if (result.EliminatedPlayerId is Guid playerId)
        {
            await MovePlayerToDeadGroupAsync(room, playerId);
            await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("PlayerEliminated", new { playerId });
        }
        if (result.GameEnded)
        {
            await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("GameEnded", GamePhaseTimerService.BuildEndedEvent(room.Game));
            await PersistCompletedGameAsync(room);
        }
        else
        {
            await BroadcastPhaseChangedAsync(room);
        }
    }

    private async Task MovePlayerToDeadGroupAsync(GameRoomEntry room, Guid playerId)
    {
        var player = room.Game.Players.Single(candidate => candidate.Id == playerId);
        foreach (var connectionId in connections.ConnectionsForUser(player.UserId))
        {
            await Groups.RemoveFromGroupAsync(connectionId, AliveGroup(room.Game.RoomCode));
            await Groups.RemoveFromGroupAsync(connectionId, MafiaGroup(room.Game.RoomCode));
            await Groups.AddToGroupAsync(connectionId, DeadGroup(room.Game.RoomCode));
        }
    }

    private async Task BroadcastVoteUpdatedAsync(GameRoomEntry room, string userId)
    {
        VoteSnapshot snapshot;
        lock (room.SyncRoot)
        {
            snapshot = GameEngine.GetVoteSnapshot(room.Game);
        }
        await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("VoteUpdated", new VoteUpdatedEvent(snapshot.Tallies, snapshot.VotedPlayerIds));
    }

    private async Task BroadcastPhaseChangedAsync(GameRoomEntry room)
    {
        DateTime endsAt;
        GamePhase phase;
        int round;
        lock (room.SyncRoot)
        {
            phase = room.Game.Phase;
            round = room.Game.Round;
            endsAt = room.PhaseStartedAtUtc.AddSeconds(DurationFor(room, phase));
        }
        await Clients.Group(RoomGroup(room.Game.RoomCode)).SendAsync("PhaseChanged", new PhaseChangedEvent(phase, round, endsAt));
    }

    private async Task PersistCompletedGameAsync(GameRoomEntry room)
    {
        lock (room.SyncRoot)
        {
            if (room.IsPersisted || room.IsPersisting)
            {
                return;
            }
            room.IsPersisting = true;
        }

        try
        {
            await persistence.SaveCompletedGameAsync(room.Game, room.Events, Context.ConnectionAborted);
            lock (room.SyncRoot)
            {
                room.IsPersisted = true;
            }
        }
        finally
        {
            lock (room.SyncRoot)
            {
                room.IsPersisting = false;
            }
        }
    }

    private bool TryConsumeChatAllowance(string userId)
    {
        var queue = ChatTimesByUser.GetOrAdd(userId, _ => new Queue<DateTime>());
        lock (queue)
        {
            var now = DateTime.UtcNow;
            var threshold = now.AddSeconds(-options.ChatRateWindowSeconds);
            while (queue.TryPeek(out var oldest) && oldest < threshold)
            {
                queue.Dequeue();
            }
            if (queue.Count >= options.ChatMessagesPerWindow)
            {
                return false;
            }
            queue.Enqueue(now);
            return true;
        }
    }

    private static int DurationFor(GameRoomEntry room, GamePhase phase) => phase switch
    {
        GamePhase.Night => room.Durations.NightSeconds ?? 45,
        GamePhase.DayResults => room.Durations.DayResultsSeconds ?? 10,
        GamePhase.DayDiscussion => room.Durations.DiscussionSeconds ?? 120,
        GamePhase.Voting => room.Durations.VotingSeconds ?? 45,
        _ => 1
    };

    private GameRoomEntry FindRoom(string roomCode) => rooms.Find(roomCode)
        ?? throw new GameRuleException("room_not_found", "Room was not found.");

    private static GamePlayer FindPlayer(GameState game, string userId) => game.Players.SingleOrDefault(player => player.UserId == userId)
        ?? throw new GameRuleException("player_not_found", "You are not a member of this room.");

    private string CurrentUserId() => Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new HubException("The authenticated token has no user identifier.");

    private Task SendErrorAsync(GameRuleException exception)
    {
        logger.LogInformation("Game action rejected: {ErrorCode} ({ConnectionId}).", exception.Code, Context.ConnectionId);
        return Clients.Caller.SendAsync("Error", new GameErrorDto(exception.Code, exception.Message));
    }

    private static void AddEvent(GameRoomEntry room, string type, Guid actorPlayerId, Guid? targetPlayerId) =>
        room.Events.Add(new GameEvent(
            Guid.NewGuid(), room.Game.Id, room.Game.Round, room.Game.Phase,
            type, actorPlayerId, targetPlayerId, DateTime.UtcNow));

    private GameStateSync BuildStateSync(GameState game, GamePlayer player, GameRoomEntry room)
    {
        DateTime? phaseEndsAt = game.Phase is GamePhase.Lobby or GamePhase.Ended
            ? null
            : room.PhaseStartedAtUtc.AddSeconds(DurationFor(room, game.Phase));
        var players = game.Players.Select(other => new GamePlayerView(
            other.Id,
            other.IsAlive,
            other.Id == player.Id ? other.Role : game.Phase == GamePhase.Ended || options.RevealEliminatedRole && !other.IsAlive ? other.Role : null)).ToArray();
        var mafiaTeammates = player.Role == GameRole.Mafia
            ? game.Players.Where(other => other.Role == GameRole.Mafia && other.Id != player.Id).Select(other => other.Id).ToArray()
            : Array.Empty<Guid>();
        return new GameStateSync(game.RoomCode, game.Phase, game.Round, phaseEndsAt,
            new GamePlayerView(player.Id, player.IsAlive, player.Role), players, mafiaTeammates);
    }
}
