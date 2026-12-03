using JwtAuth.Domain.Entities;

namespace JwtAuth.Domain.Interfaces;

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken);
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task<bool> TryRevokeAsync(long id, DateTime revokedAtUtc, CancellationToken cancellationToken);
}
