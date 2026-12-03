using JwtAuth.Domain.Entities;
using JwtAuth.Domain.Game;
using JwtAuth.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JwtAuth.API.Games;

public sealed class GamePersistenceService(ApplicationDbContext dbContext)
{
    public async Task SaveCompletedGameAsync(
        GameState game,
        IReadOnlyCollection<GameEvent> events,
        CancellationToken cancellationToken)
    {
        if (game.StartedAtUtc is null || game.EndedAtUtc is null || game.WinnerTeam is null)
        {
            return;
        }

        if (await dbContext.Games.AnyAsync(record => record.Id == game.Id, cancellationToken))
        {
            return;
        }

        var record = new GameRecord
        {
            Id = game.Id,
            RoomCode = game.RoomCode,
            HostUserId = game.HostUserId,
            Status = GameStatus.Completed,
            WinnerTeam = game.WinnerTeam,
            RoundsPlayed = game.Round,
            StartedAtUtc = game.StartedAtUtc.Value,
            EndedAtUtc = game.EndedAtUtc.Value,
            Players = game.Players.Where(player => player.Role.HasValue && player.Team.HasValue).Select(player => new GamePlayerRecord
            {
                Id = player.Id,
                GameId = game.Id,
                UserId = player.UserId,
                Role = player.Role!.Value,
                Team = player.Team!.Value,
                IsAlive = player.IsAlive,
                IsWinner = player.IsWinner,
                EliminatedInRound = player.EliminatedInRound
            }).ToArray(),
            Events = events.Select(gameEvent => new GameEventRecord
            {
                Id = gameEvent.Id,
                GameId = game.Id,
                Round = gameEvent.Round,
                Phase = gameEvent.Phase,
                Type = gameEvent.Type,
                ActorPlayerId = gameEvent.ActorPlayerId,
                TargetPlayerId = gameEvent.TargetPlayerId,
                CreatedAtUtc = gameEvent.CreatedAtUtc
            }).ToArray()
        };

        dbContext.Games.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
