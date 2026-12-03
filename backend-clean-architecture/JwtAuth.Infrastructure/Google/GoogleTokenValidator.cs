using Google.Apis.Auth;
using JwtAuth.Application.Exceptions;
using JwtAuth.Application.Interfaces;
using JwtAuth.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JwtAuth.Infrastructure.Google;

public sealed class GoogleTokenValidator(IOptions<GoogleOptions> options) : IGoogleTokenValidator
{
    public async Task<GoogleUser> ValidateAsync(string idToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ClientId))
        {
            throw new AuthException("Google sign-in is not configured on the server.", 503);
        }

        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = [options.Value.ClientId]
            });

            return new GoogleUser(payload.Name, payload.Email, payload.EmailVerified);
        }
        catch (InvalidJwtException)
        {
            throw new AuthException("Google ID token is invalid or has the wrong audience.", 401);
        }
    }
}
