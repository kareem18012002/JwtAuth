using FluentValidation;
using JwtAuth.Application.DTOs;
using JwtAuth.Application.Exceptions;
using JwtAuth.Application.Interfaces;
using JwtAuth.Domain.Entities;
using JwtAuth.Domain.Interfaces;

namespace JwtAuth.Application.Services;

public sealed class AuthService(
    IUserAccountService accounts,
    ITokenService tokens,
    IGoogleTokenValidator googleTokenValidator,
    IRefreshTokenRepository refreshTokens) : IAuthService
{
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        if (await accounts.FindByEmailAsync(email) is not null)
        {
            throw new AuthException("An account with this email already exists.", 409);
        }

        var errors = await accounts.CreateAsync(request.FullName.Trim(), email, request.Password, false);
        if (errors.Count > 0)
        {
            if (errors.Any(error => error.Contains("Duplicate", StringComparison.OrdinalIgnoreCase)))
            {
                throw new AuthException("An account with this email already exists.", 409);
            }

            throw new ValidationException(errors.Select(error => new FluentValidation.Results.ValidationFailure("Password", error)));
        }

        var user = await accounts.FindByEmailAsync(email)
            ?? throw new InvalidOperationException("The newly created user could not be loaded.");
        return await CreateSessionAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        if (!await accounts.CheckPasswordAsync(email, request.Password))
        {
            throw new AuthException("Email or password is incorrect.", 401);
        }

        var user = await accounts.FindByEmailAsync(email)
            ?? throw new AuthException("Email or password is incorrect.", 401);
        return await CreateSessionAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> LoginWithGoogleAsync(GoogleLoginRequest request, CancellationToken cancellationToken)
    {
        var googleUser = await googleTokenValidator.ValidateAsync(request.IdToken, cancellationToken);
        if (!googleUser.EmailVerified)
        {
            throw new AuthException("Google account email is not verified.", 401);
        }

        var user = await accounts.FindByEmailAsync(googleUser.Email);
        if (user is null)
        {
            var errors = await accounts.CreateAsync(googleUser.FullName, googleUser.Email, null, true);
            user = await accounts.FindByEmailAsync(googleUser.Email);
            if (user is null)
            {
                throw new InvalidOperationException($"Unable to create the Google account: {string.Join("; ", errors)}");
            }
        }

        return await CreateSessionAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var hash = tokens.HashRefreshToken(request.RefreshToken);
        var storedToken = await refreshTokens.FindByHashAsync(hash, cancellationToken);
        if (storedToken is null || storedToken.RevokedAtUtc is not null || storedToken.ExpiresAtUtc <= now)
        {
            throw new AuthException("Refresh token is invalid or expired.", 401);
        }

        if (!await refreshTokens.TryRevokeAsync(storedToken.Id, now, cancellationToken))
        {
            throw new AuthException("Refresh token is invalid or expired.", 401);
        }

        var user = await accounts.FindByIdAsync(storedToken.UserId)
            ?? throw new AuthException("The account for this refresh token no longer exists.", 401);
        return await CreateSessionAsync(user, cancellationToken);
    }

    public async Task<UserResponse> GetCurrentUserAsync(string userId, CancellationToken cancellationToken)
    {
        return await accounts.FindByIdAsync(userId)
            ?? throw new AuthException("User account was not found.", 404);
    }

    private async Task<AuthResponse> CreateSessionAsync(UserResponse user, CancellationToken cancellationToken)
    {
        var accessToken = tokens.CreateAccessToken(user);
        var expiresAtUtc = tokens.AccessTokenExpiresAtUtc;
        var refreshToken = tokens.CreateRefreshToken();
        var refreshTokenEntity = new RefreshToken(
            user.Id,
            tokens.HashRefreshToken(refreshToken),
            tokens.RefreshTokenExpiresAtUtc,
            DateTime.UtcNow);

        await refreshTokens.AddAsync(refreshTokenEntity, cancellationToken);
        return new AuthResponse(accessToken, refreshToken, expiresAtUtc, user);
    }
}
