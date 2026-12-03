using JwtAuth.Application.DTOs;

namespace JwtAuth.Application.Interfaces;

public interface ITokenService
{
    DateTime AccessTokenExpiresAtUtc { get; }
    DateTime RefreshTokenExpiresAtUtc { get; }
    string CreateAccessToken(UserResponse user);
    string CreateRefreshToken();
    string HashRefreshToken(string refreshToken);
}
