using Mafia.Api.Contracts;
using Mafia.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace Mafia.Api.Controllers;

[Authorize, Route("rooms")]
public sealed class RoomsController(MafiaGameService game) : ApiControllerBase
{
    [HttpPost]
    public Task<RoomDetailsResponse> Create(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateRoomRequest? request,
        CancellationToken ct) => game.CreateAsync(CurrentPlayerId, request, ct);

    [HttpGet("{code}"), EnableRateLimiting("room-lookup")]
    public Task<RoomDetailsResponse> Get(string code, CancellationToken ct) => game.GetRoomAsync(code, ct);

    [HttpPost("{code}/join"), EnableRateLimiting("room-lookup")]
    public Task<RoomDetailsResponse> Join(string code, JoinRoomRequest? request, CancellationToken ct) =>
        game.JoinAsync(code, CurrentPlayerId, request?.DisplayName, ct);

    [HttpPost("{code}/leave")]
    public async Task<IActionResult> Leave(string code, CancellationToken ct)
    {
        await game.LeaveAsync(code, CurrentPlayerId, ct);
        return NoContent();
    }

    [HttpPut("{code}/presence")]
    public async Task<IActionResult> Presence(string code, PresenceRequest request, CancellationToken ct)
    {
        await game.PresenceAsync(code, CurrentPlayerId, request.IsConnected, ct);
        return NoContent();
    }

    [HttpPut("{code}/settings")]
    public Task<RoomDetailsResponse> Settings(string code, CreateRoomRequest request, CancellationToken ct) =>
        game.UpdateSettingsAsync(code, CurrentPlayerId, request, ct);

    [HttpPost("{code}/start")]
    public async Task<IActionResult> Start(string code, CancellationToken ct)
    {
        await game.StartAsync(code, CurrentPlayerId, ct);
        return Accepted(await game.StateAsync(code, CurrentPlayerId, ct));
    }

    [HttpGet("{code}/results")]
    public Task<GameResultResponse> Results(string code, CancellationToken ct) =>
        game.ResultsAsync(code, CurrentPlayerId, ct);

    [HttpPost("{code}/rematch")]
    public Task<RoomDetailsResponse> Rematch(string code, CancellationToken ct) =>
        game.RematchAsync(code, CurrentPlayerId, ct);

    [HttpGet("{code}/state")]
    public Task<GameStateResponse> State(string code, CancellationToken ct) => game.StateAsync(code, CurrentPlayerId, ct);

    [HttpPost("{code}/night/action")]
    public Task<GameStateResponse> NightAction(string code, TargetActionRequest request, CancellationToken ct) =>
        game.ActAtNightAsync(code, CurrentPlayerId, request, ct);

    [HttpPost("{code}/vote")]
    public Task<GameStateResponse> Vote(string code, VoteRequest request, CancellationToken ct) =>
        game.VoteAsync(code, CurrentPlayerId, request, ct);

    [HttpGet("{code}/chat")]
    public Task<IReadOnlyList<ChatMessageResponse>> Messages(string code, CancellationToken ct) =>
        game.MessagesAsync(code, CurrentPlayerId, ct);

    [HttpPost("{code}/chat"), EnableRateLimiting("chat")]
    public Task<ChatMessageResponse> SendMessage(string code, SendMessageRequest request, CancellationToken ct) =>
        game.SendMessageAsync(code, CurrentPlayerId, request, ct);
}
