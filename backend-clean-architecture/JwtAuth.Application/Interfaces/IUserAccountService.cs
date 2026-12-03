using JwtAuth.Application.DTOs;

namespace JwtAuth.Application.Interfaces;

public interface IUserAccountService
{
    Task<UserResponse?> FindByEmailAsync(string email);
    Task<UserResponse?> FindByIdAsync(string userId);
    Task<bool> CheckPasswordAsync(string email, string password);
    Task<IReadOnlyList<string>> CreateAsync(string fullName, string email, string? password, bool emailConfirmed);
}
