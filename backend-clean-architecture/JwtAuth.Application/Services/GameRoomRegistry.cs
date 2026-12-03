using System.Collections.Concurrent;
using System.Security.Cryptography;
using JwtAuth.Application.Configuration;
using JwtAuth.Application.DTOs.Games;
using JwtAuth.Domain.Entities;
using JwtAuth.Domain.Game;

namespace JwtAuth.Application.Services;

public sealed class GameRoomEntry(GameState game, RoomDurationsRequest durations, DateTime phaseStartedAtUtc)
{
    public GameState Game { get; } = game;
    public RoomDurationsRequest Durations { get; } = durations;
    public object SyncRoot { get; } = new();
    public DateTime PhaseStartedAtUtc { get; set; } = phaseStartedAtUtc;
    public bool IsPersisted { get; set; }
    public bool IsPersisting { get; set; }
    public HashSet<string> DisconnectedUsers { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, DateTime> DisconnectedAtByUser { get; } = new(StringComparer.Ordinal);
    public List<GameEvent> Events { get; } = [];
}

public sealed class GameRoomRegistry(GameOptions options)
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly object _membershipSync = new();
    private readonly ConcurrentDictionary<string, GameRoomEntry> _rooms = new(StringComparer.OrdinalIgnoreCase);

    public GameRoomEntry Create(string hostUserId, int? maxPlayers, RoomDurationsRequest? durations)
    {
        lock (_membershipSync)
        {
            if (FindByUser(hostUserId) is not null)
            {
                throw new GameRuleException("already_in_room", "Leave the current room before creating another one.");
            }

            var capacity = maxPlayers ?? options.MaximumPlayers;
            if (capacity < options.MinimumPlayers || capacity > options.MaximumPlayers)
            {
                throw new GameRuleException("invalid_player_limit", $"Room capacity must be between {options.MinimumPlayers} and {options.MaximumPlayers}.");
            }

            var resolvedDurations = NormalizeDurations(durations);
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var code = CreateCode();
                var now = DateTime.UtcNow;
                var game = GameEngine.CreateGame(code, hostUserId, capacity, now);
                var entry = new GameRoomEntry(game, resolvedDurations, now);
                if (_rooms.TryAdd(code, entry))
                {
                    return entry;
                }
            }

            throw new InvalidOperationException("Unable to allocate a unique room code.");
        }
    }

    public GameRoomEntry? Find(string roomCode) => _rooms.TryGetValue(roomCode, out var room) ? room : null;

    public GameRoomEntry? FindByUser(string userId)
    {
        foreach (var room in _rooms.Values)
        {
            lock (room.SyncRoot)
            {
                if (room.Game.Phase != GamePhase.Ended && room.Game.Players.Any(player => player.UserId == userId))
                {
                    return room;
                }
            }
        }

        return null;
    }

    public IReadOnlyList<GameRoomEntry> AllRooms => _rooms.Values.ToArray();

    public bool Remove(string roomCode) => _rooms.TryRemove(roomCode, out _);

    public GamePlayer Join(string roomCode, string userId)
    {
        lock (_membershipSync)
        {
            var room = Find(roomCode) ?? throw new GameRuleException("room_not_found", "Room was not found.");
            if (FindByUser(userId) is not null)
            {
                throw new GameRuleException("already_in_room", "Leave the current room before joining another one.");
            }

            lock (room.SyncRoot)
            {
                var player = GameEngine.JoinGame(room.Game, userId);
                room.DisconnectedUsers.Remove(userId);
                room.DisconnectedAtByUser.Remove(userId);
                return player;
            }
        }
    }

    public RoomResponse GetLobby(string roomCode, string userId)
    {
        var room = Find(roomCode) ?? throw new GameRuleException("room_not_found", "Room was not found.");
        lock (room.SyncRoot)
        {
            if (!room.Game.Players.Any(player => player.UserId == userId))
            {
                throw new GameRuleException("not_room_member", "You are not a member of this room.");
            }
            if (room.Game.Phase != GamePhase.Lobby)
            {
                throw new GameRuleException("game_already_started", "Room details are available only before the game starts.");
            }

            return ToRoomResponse(room.Game);
        }
    }

    public static RoomResponse ToRoomResponse(GameState game) => new(
        game.RoomCode,
        game.HostUserId,
        game.MaxPlayers,
        game.Phase,
        game.Players.Select(player => new RoomPlayerDto(player.Id, player.UserId, player.UserId == game.HostUserId, player.JoinedAtUtc)).ToArray());

    private RoomDurationsRequest NormalizeDurations(RoomDurationsRequest? requested)
    {
        var value = requested ?? new RoomDurationsRequest();
        var result = new RoomDurationsRequest(
            value.NightSeconds ?? options.NightSeconds,
            value.DayResultsSeconds ?? options.DayResultsSeconds,
            value.DiscussionSeconds ?? options.DiscussionSeconds,
            value.VotingSeconds ?? options.VotingSeconds);
        if (result.NightSeconds is < 5 or > 600 || result.DayResultsSeconds is < 1 or > 120 ||
            result.DiscussionSeconds is < 5 or > 1800 || result.VotingSeconds is < 5 or > 600)
        {
            throw new GameRuleException("invalid_phase_duration", "Phase durations are outside the allowed limits.");
        }

        return result;
    }

    private static string CreateCode()
    {
        Span<char> code = stackalloc char[6];
        for (var index = 0; index < code.Length; index++)
        {
            code[index] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return new string(code);
    }
}
