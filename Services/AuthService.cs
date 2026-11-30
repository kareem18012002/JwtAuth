using Google.Apis.Auth;
using Mafia.Api.Domain;
using Mafia.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Mafia.Api.Services;

public sealed class AuthService(AppDbContext db, TokenService tokens, IConfiguration configuration)
{
    public async Task<AuthResponse> GuestAsync(string displayName, CancellationToken cancellationToken)
    {
        var name = NormalizeName(displayName);
        var player = new Player { Id = Guid.NewGuid(), DisplayName = name };
        db.Players.Add(player);
        await db.SaveChangesAsync(cancellationToken);
        return await tokens.IssueAsync(player, cancellationToken);
    }

    public async Task<AuthResponse> GoogleAsync(string idToken, CancellationToken cancellationToken)
    {
        var audience = configuration["Auth:GoogleClientId"];
        if (string.IsNullOrWhiteSpace(audience))
            throw new DomainException(StatusCodes.Status503ServiceUnavailable, "Google sign-in is not configured on this server.");
        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [audience] });
        }
        catch (InvalidJwtException)
        {
            throw new DomainException(StatusCodes.Status401Unauthorized, "Google ID token is invalid.");
        }
        var subject = payload.Subject;
        var player = await db.Players.SingleOrDefaultAsync(x => x.GoogleSubject == subject, cancellationToken);
        if (player is null)
        {
            player = new Player
            {
                Id = Guid.NewGuid(),
                GoogleSubject = subject,
                DisplayName = NormalizeName(payload.Name ?? payload.Email ?? "Player")
            };
            db.Players.Add(player);
        }
        await db.SaveChangesAsync(cancellationToken);
        return await tokens.IssueAsync(player, cancellationToken);
    }

    public async Task<Player> GetPlayerAsync(Guid playerId, CancellationToken cancellationToken) =>
        await db.Players.FindAsync([playerId], cancellationToken)
        ?? throw new DomainException(StatusCodes.Status401Unauthorized, "Account no longer exists.");

    public async Task<Player> UpdateProfileAsync(Guid playerId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
    {
        var player = await GetPlayerAsync(playerId, cancellationToken);
        player.DisplayName = NormalizeName(displayName);
        if (avatarUrl is not null)
        {
            if (!Uri.TryCreate(avatarUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new DomainException(StatusCodes.Status400BadRequest, "avatarUrl must be a valid HTTPS URL.");
            player.AvatarUrl = avatarUrl;
        }
        await db.SaveChangesAsync(cancellationToken);
        return player;
    }

    private static string NormalizeName(string value)
    {
        var name = string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length is < 2 or > 18)
            throw new DomainException(StatusCodes.Status400BadRequest, "Display name must contain 2 to 18 characters.");
        return name;
    }
}
