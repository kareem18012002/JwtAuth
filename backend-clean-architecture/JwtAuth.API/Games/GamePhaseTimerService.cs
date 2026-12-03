using JwtAuth.Application.Configuration;
using JwtAuth.Application.Services;
using JwtAuth.Domain.Game;
using JwtAuth.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;

namespace JwtAuth.API.Games;

public sealed class GamePhaseTimerService(
    GameRoomRegistry rooms,
    GameOptions options,
    GameConnectionTracker connections,
    IHubContext<GameHub> hubContext,
    IServiceScopeFactory scopeFactory,
    ILogger<GamePhaseTimerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var room in rooms.AllRooms)
            {
                try
                {
                    await AdvanceIfDueAsync(room, stoppingToken);
                    await ExpireDisconnectedPlayersAsync(room, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Failed to advance game room {RoomCode}.", room.Game.RoomCode);
                }
            }
        }
    }

    private async Task AdvanceIfDueAsync(GameRoomEntry room, CancellationToken cancellationToken)
    {
        GamePhase phase;
        int round;
        DateTime endsAt;
        NightResultEvent? nightResult = null;
        Guid? eliminatedPlayerId = null;
        GameEndedEvent? endedEvent = null;
        lock (room.SyncRoot)
        {
            var game = room.Game;
            if (game.Phase is GamePhase.Lobby or GamePhase.Ended)
            {
                return;
            }

            var duration = DurationFor(room, game.Phase);
            endsAt = room.PhaseStartedAtUtc.AddSeconds(duration);
            if (DateTime.UtcNow < endsAt)
            {
                return;
            }

            switch (game.Phase)
            {
                case GamePhase.Night:
                    var night = GameEngine.ResolveNight(game, options.RevealEliminatedRole, DateTime.UtcNow);
                    eliminatedPlayerId = night.EliminatedPlayerId;
                    nightResult = new NightResultEvent(night.EliminatedPlayerId, night.RevealedRole);
                    if (night.EliminatedPlayerId is Guid nightEliminationId)
                    {
                        room.Events.Add(new GameEvent(Guid.NewGuid(), game.Id, game.Round, GamePhase.Night,
                            "NightElimination", nightEliminationId, null, DateTime.UtcNow));
                    }
                    if (night.GameEnded)
                    {
                        endedEvent = BuildEndedEvent(game);
                    }
                    break;
                case GamePhase.DayResults:
                    GameEngine.StartDayDiscussion(game);
                    break;
                case GamePhase.DayDiscussion:
                    GameEngine.StartVoting(game);
                    break;
                case GamePhase.Voting:
                    var vote = GameEngine.ResolveVoting(game, DateTime.UtcNow);
                    eliminatedPlayerId = vote.EliminatedPlayerId;
                    if (vote.EliminatedPlayerId is Guid voteEliminationId)
                    {
                        room.Events.Add(new GameEvent(Guid.NewGuid(), game.Id, game.Round, GamePhase.Voting,
                            "VoteElimination", voteEliminationId, null, DateTime.UtcNow));
                    }
                    if (vote.GameEnded)
                    {
                        endedEvent = BuildEndedEvent(game);
                    }
                    break;
            }

            room.PhaseStartedAtUtc = DateTime.UtcNow;
            phase = game.Phase;
            round = game.Round;
            endsAt = room.PhaseStartedAtUtc.AddSeconds(DurationFor(room, phase));
        }

        if (nightResult is not null)
        {
            await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode)).SendAsync("NightResult", nightResult, cancellationToken);
        }
        if (eliminatedPlayerId is not null)
        {
            await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode)).SendAsync("PlayerEliminated", new { playerId = eliminatedPlayerId }, cancellationToken);
        }

        await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode))
            .SendAsync("PhaseChanged", new PhaseChangedEvent(phase, round, endsAt), cancellationToken);
        if (endedEvent is not null)
        {
            await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode)).SendAsync("GameEnded", endedEvent, cancellationToken);
            await PersistOnceAsync(room, cancellationToken);
        }
    }

    private async Task ExpireDisconnectedPlayersAsync(GameRoomEntry room, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        List<(string UserId, Guid? PlayerId)> expired;
        lock (room.SyncRoot)
        {
            expired = room.DisconnectedAtByUser
                .Where(pair => now - pair.Value >= TimeSpan.FromSeconds(options.ReconnectGraceSeconds))
                .Select(pair => (pair.Key, room.Game.Players.SingleOrDefault(player => player.UserId == pair.Key)?.Id))
                .ToList();
            foreach (var item in expired)
            {
                room.DisconnectedAtByUser.Remove(item.UserId);
                room.DisconnectedUsers.Remove(item.UserId);
                if (item.PlayerId is Guid playerId)
                {
                    room.Events.Add(new JwtAuth.Domain.Game.GameEvent(
                        Guid.NewGuid(), room.Game.Id, room.Game.Round, room.Game.Phase,
                        "ReconnectTimeout", playerId, null, now));
                }
                GameEngine.ExpireDisconnectedPlayer(room.Game, item.UserId, now);
            }
        }

        foreach (var item in expired)
        {
            if (item.PlayerId is Guid playerId)
            {
                var player = room.Game.Players.SingleOrDefault(candidate => candidate.Id == playerId);
                if (player is not null)
                {
                    foreach (var connectionId in connections.ConnectionsForUser(item.UserId))
                    {
                        await hubContext.Groups.RemoveFromGroupAsync(connectionId, GameHub.AliveGroup(room.Game.RoomCode), cancellationToken);
                        await hubContext.Groups.RemoveFromGroupAsync(connectionId, GameHub.MafiaGroup(room.Game.RoomCode), cancellationToken);
                        await hubContext.Groups.AddToGroupAsync(connectionId, GameHub.DeadGroup(room.Game.RoomCode), cancellationToken);
                    }
                }
            }
            await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode))
                .SendAsync("PlayerLeft", new { userId = item.UserId, reason = "reconnect_timeout" }, cancellationToken);
        }

        if (room.Game.Phase == GamePhase.Ended)
        {
            await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode))
                .SendAsync("GameEnded", BuildEndedEvent(room.Game), cancellationToken);
            await PersistOnceAsync(room, cancellationToken);
        }
    }

    private async Task PersistOnceAsync(GameRoomEntry room, CancellationToken cancellationToken)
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
            await using var scope = scopeFactory.CreateAsyncScope();
            var persistence = scope.ServiceProvider.GetRequiredService<GamePersistenceService>();
            await persistence.SaveCompletedGameAsync(room.Game, room.Events, cancellationToken);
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

    private static int DurationFor(GameRoomEntry room, GamePhase phase) => phase switch
    {
        GamePhase.Night => room.Durations.NightSeconds ?? 45,
        GamePhase.DayResults => room.Durations.DayResultsSeconds ?? 10,
        GamePhase.DayDiscussion => room.Durations.DiscussionSeconds ?? 120,
        GamePhase.Voting => room.Durations.VotingSeconds ?? 45,
        _ => 1
    };

    internal static GameEndedEvent BuildEndedEvent(JwtAuth.Domain.Entities.GameState game) => new(
        game.WinnerTeam ?? GameTeam.Citizens,
        game.Players.Where(player => player.IsWinner).Select(player => player.Id).ToArray(),
        game.Players.Where(player => player.Role.HasValue).ToDictionary(player => player.Id, player => player.Role!.Value));
}
