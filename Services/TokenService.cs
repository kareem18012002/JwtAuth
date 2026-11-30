using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mafia.Api.Domain;
using Mafia.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Mafia.Api.Services;

public sealed record AuthResponse(Guid UserId, string DisplayName, string? AvatarUrl,
    string AccessToken, DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);

public sealed class TokenService(AppDbContext db, IConfiguration configuration)
{
    public async Task<AuthResponse> IssueAsync(Player player, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var accessExpiry = now.AddMinutes(20);
        var refreshExpiry = now.AddDays(30);
        var rawRefresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        db.RefreshSessions.Add(new RefreshSession
        {
            Id = Guid.NewGuid(),
            PlayerId = player.Id,
            TokenHash = Hash(rawRefresh),
            ExpiresAt = refreshExpiry
        });
        await db.SaveChangesAsync(cancellationToken);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Auth:SigningKey"]!));
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, player.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Name, player.DisplayName),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var token = new JwtSecurityToken(
            issuer: configuration["Auth:Issuer"], audience: configuration["Auth:Audience"],
            claims: claims, notBefore: now.UtcDateTime, expires: accessExpiry.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new AuthResponse(player.Id, player.DisplayName, player.AvatarUrl,
            new JwtSecurityTokenHandler().WriteToken(token), accessExpiry, rawRefresh, refreshExpiry);
    }

    public async Task<AuthResponse> RefreshAsync(string rawToken, CancellationToken cancellationToken)
    {
        var session = await db.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == Hash(rawToken), cancellationToken);
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new DomainException(StatusCodes.Status401Unauthorized, "Refresh token is invalid or expired.");
        var player = await db.Players.FindAsync([session.PlayerId], cancellationToken)
            ?? throw new DomainException(StatusCodes.Status401Unauthorized, "Account no longer exists.");
        session.RevokedAt = DateTimeOffset.UtcNow;
        return await IssueAsync(player, cancellationToken);
    }

    public async Task RevokeAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = Hash(rawToken);
        var session = await db.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (session is not null && session.RevokedAt is null)
        {
            session.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
