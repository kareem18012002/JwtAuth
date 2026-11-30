using Mafia.Api.Contracts;
using Mafia.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mafia.Api.Controllers;

[Authorize, Route("profile")]
public sealed class ProfileController(AuthService auth) : ApiControllerBase
{
    [HttpGet]
    public async Task<ProfileResponse> Get(CancellationToken ct)
    {
        var player = await auth.GetPlayerAsync(CurrentPlayerId, ct);
        return new(player.Id, player.DisplayName, player.AvatarUrl, player.CreatedAt);
    }

    [HttpPut]
    public async Task<ProfileResponse> Put(UpdateProfileRequest request, CancellationToken ct)
    {
        var player = await auth.UpdateProfileAsync(CurrentPlayerId, request.DisplayName, request.AvatarUrl, ct);
        return new(player.Id, player.DisplayName, player.AvatarUrl, player.CreatedAt);
    }
}
