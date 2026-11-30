using Mafia.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Mafia.Api.Hubs;

[Authorize]
public sealed class RoomHub(MafiaGameService game) : Hub
{
    private const string RoomCodesKey = "room-codes";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, MafiaGameService.UserGroup(PlayerId()));
        await base.OnConnectedAsync();
    }

    public async Task JoinRoom(string code)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var playerId = PlayerId();
        await game.JoinHubAsync(normalized, playerId, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, MafiaGameService.Group(normalized));
        var rooms = Context.Items.TryGetValue(RoomCodesKey, out var saved) && saved is HashSet<string> existing
            ? existing : new HashSet<string>(StringComparer.Ordinal);
        rooms.Add(normalized);
        Context.Items[RoomCodesKey] = rooms;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue(RoomCodesKey, out var saved) && saved is HashSet<string> rooms)
            foreach (var code in rooms)
                try { await game.DisconnectAsync(code, PlayerId(), CancellationToken.None); }
                catch (Exception) { /* A reconnect may already have removed this membership. */ }
        await base.OnDisconnectedAsync(exception);
    }

    private Guid PlayerId()
    {
        var value = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? Context.User?.FindFirst("sub")?.Value;
        return Guid.TryParse(value, out var playerId) ? playerId : throw new HubException("Invalid account.");
    }
}
