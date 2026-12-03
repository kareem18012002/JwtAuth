using JwtAuth.Domain.Entities;
using JwtAuth.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace JwtAuth.Infrastructure.Persistence;

public sealed class RefreshTokenRepository(ApplicationDbContext dbContext) : IRefreshTokenRepository
{
    public async Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken)
    {
        await dbContext.RefreshTokens.AddAsync(refreshToken, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

    public async Task<bool> TryRevokeAsync(long id, DateTime revokedAtUtc, CancellationToken cancellationToken)
    {
        var updated = await dbContext.RefreshTokens
            .Where(token => token.Id == id && token.RevokedAtUtc == null && token.ExpiresAtUtc > revokedAtUtc)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAtUtc, revokedAtUtc), cancellationToken);
        return updated == 1;
    }
}
