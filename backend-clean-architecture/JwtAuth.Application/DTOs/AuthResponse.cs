namespace JwtAuth.Application.DTOs;

public sealed record UserResponse(string Id, string FullName, string Email);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAtUtc,
    UserResponse User);
