using System.Security.Claims;
using JwtAuth.Application.DTOs.Games;
using JwtAuth.Application.Exceptions;
using JwtAuth.Domain.Game;
using JwtAuth.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JwtAuth.API.Controllers;

[ApiController]
[Authorize]
public sealed class GameStatsController(ApplicationDbContext dbContext) : ControllerBase
{
    [HttpGet("api/games/history")]
    public async Task<ActionResult<IReadOnlyList<GameHistoryDto>>> History(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var history = await dbContext.GamePlayers.AsNoTracking()
            .Where(player => player.UserId == userId)
            .OrderByDescending(player => player.Game.EndedAtUtc)
            .Take(50)
            .Select(player => new GameHistoryDto(
                player.GameId,
                player.Game.RoomCode,
                player.Game.WinnerTeam,
                player.Role,
                player.IsWinner,
                player.Game.RoundsPlayed,
                player.Game.StartedAtUtc,
                player.Game.EndedAtUtc))
            .ToArrayAsync(cancellationToken);
        return Ok(history);
    }

    [HttpGet("api/players/me/stats")]
    public async Task<ActionResult<PlayerGameStatsDto>> Stats(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var rows = await dbContext.GamePlayers.AsNoTracking()
            .Where(player => player.UserId == userId)
            .Select(player => new { player.Role, player.IsWinner })
            .ToArrayAsync(cancellationToken);

        var byRole = Enum.GetValues<GameRole>().ToDictionary(
            role => role,
            role =>
            {
                var roleRows = rows.Where(row => row.Role == role).ToArray();
                var wins = roleRows.Count(row => row.IsWinner);
                return new RoleStatsDto(roleRows.Length, wins, roleRows.Length == 0 ? 0 : (double)wins / roleRows.Length);
            });
        var totalWins = rows.Count(row => row.IsWinner);
        return Ok(new PlayerGameStatsDto(rows.Length, totalWins, rows.Length == 0 ? 0 : (double)totalWins / rows.Length, byRole));
    }

    private string CurrentUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new AuthException("The authenticated token has no user identifier.", StatusCodes.Status401Unauthorized);
}
