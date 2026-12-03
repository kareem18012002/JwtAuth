namespace JwtAuth.Application.Interfaces;

public sealed record GoogleUser(string FullName, string Email, bool EmailVerified);

public interface IGoogleTokenValidator
{
    Task<GoogleUser> ValidateAsync(string idToken, CancellationToken cancellationToken);
}
