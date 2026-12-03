using System.Security.Claims;
using JwtAuth.API.Games;
using JwtAuth.Application.DTOs.Games;
using JwtAuth.Application.Exceptions;
using JwtAuth.Application.Services;
using JwtAuth.Domain.Game;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace JwtAuth.API.Controllers;

[ApiController]
[Authorize]
[Route("api/rooms")]
public sealed class RoomsController(
    GameRoomRegistry rooms,
    GameConnectionTracker connections,
    IHubContext<GameHub> hubContext) : ControllerBase
{
    [HttpPost]
    public ActionResult<RoomResponse> Create(CreateRoomRequest request)
    {
        var userId = CurrentUserId();
        var room = rooms.Create(userId, request.MaxPlayers, request.Durations);
        lock (room.SyncRoot)
        {
            return Ok(GameRoomRegistry.ToRoomResponse(room.Game));
        }
    }

    [HttpPost("join")]
    public async Task<ActionResult<RoomResponse>> Join(JoinRoomRequest request)
    {
        var userId = CurrentUserId();
        if (string.IsNullOrWhiteSpace(request.RoomCode))
        {
            throw new GameRuleException("invalid_room_code", "RoomCode is required.");
        }

        var room = rooms.Find(request.RoomCode) ?? throw new GameRuleException("room_not_found", "Room was not found.");
        var player = rooms.Join(room.Game.RoomCode, userId);
        await hubContext.Clients.Group(GameHub.RoomGroup(room.Game.RoomCode)).SendAsync("PlayerJoined", new
        {
            playerId = player.Id,
            userId = player.UserId,
            joinedAtUtc = player.JoinedAtUtc
        });
        lock (room.SyncRoot)
        {
            return Ok(GameRoomRegistry.ToRoomResponse(room.Game));
        }
    }

    [HttpPost("{code}/leave")]
    public async Task<IActionResult> Leave(string code)
    {
        var userId = CurrentUserId();
        var room = rooms.Find(code) ?? throw new GameRuleException("room_not_found", "Room was not found.");
        var leftLobby = false;
        lock (room.SyncRoot)
        {
            if (!room.Game.Players.Any(player => player.UserId == userId))
            {
                throw new GameRuleException("not_room_member", "You are not a member of this room.");
            }
            if (room.Game.Phase == GamePhase.Lobby)
            {
                GameEngine.LeaveLobby(room.Game, userId);
                leftLobby = true;
                if (room.Game.Players.Count == 0)
                {
                    rooms.Remove(code);
                }
            }
            else if (room.Game.Phase != GamePhase.Ended)
            {
                room.DisconnectedUsers.Add(userId);
                room.DisconnectedAtByUser[userId] = DateTime.UtcNow;
            }
        }

        if (leftLobby)
        {
            await hubContext.Clients.Group(GameHub.RoomGroup(code)).SendAsync("PlayerLeft", new { userId });
        }
        foreach (var connectionId in connections.ConnectionsForUser(userId))
        {
            connections.LeftRoom(connectionId);
            await hubContext.Groups.RemoveFromGroupAsync(connectionId, GameHub.RoomGroup(code));
            await hubContext.Groups.RemoveFromGroupAsync(connectionId, GameHub.AliveGroup(code));
            await hubContext.Groups.RemoveFromGroupAsync(connectionId, GameHub.MafiaGroup(code));
            await hubContext.Groups.RemoveFromGroupAsync(connectionId, GameHub.DeadGroup(code));
        }
        return NoContent();
    }

    [HttpGet("{code}")]
    public ActionResult<RoomResponse> Get(string code) => Ok(rooms.GetLobby(code, CurrentUserId()));

    private string CurrentUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new AuthException("The authenticated token has no user identifier.", StatusCodes.Status401Unauthorized);
}
