using Mafia.Api.Contracts;
using Mafia.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Mafia.Api.Controllers;

[Route("auth")]
public sealed class AuthController(AuthService auth, TokenService tokens) : ApiControllerBase
{
    [AllowAnonymous, HttpPost("guest"), EnableRateLimiting("guest-login")]
    public Task<AuthResponse> Guest(GuestLoginRequest request, CancellationToken ct) => auth.GuestAsync(request.DisplayName, ct);

    [AllowAnonymous, HttpPost("google")]
    public Task<AuthResponse> Google(GoogleLoginRequest request, CancellationToken ct) => auth.GoogleAsync(request.IdToken, ct);

    [AllowAnonymous, HttpPost("refresh")]
    public async Task<AuthResponse> Refresh(RefreshRequest request, CancellationToken ct) => await tokens.RefreshAsync(request.RefreshToken, ct);

    [AllowAnonymous, HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await tokens.RevokeAsync(request.RefreshToken, ct);
        return NoContent();
    }
}
