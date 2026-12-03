using JwtAuth.Application.DTOs;
using JwtAuth.Application.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace JwtAuth.Infrastructure.Identity;

public sealed class IdentityUserAccountService(UserManager<ApplicationUser> userManager) : IUserAccountService
{
    public async Task<UserResponse?> FindByEmailAsync(string email)
    {
        var user = await userManager.FindByEmailAsync(email);
        return user is null ? null : ToResponse(user);
    }

    public async Task<UserResponse?> FindByIdAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : ToResponse(user);
    }

    public async Task<bool> CheckPasswordAsync(string email, string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        return user is not null && await userManager.CheckPasswordAsync(user, password);
    }

    public async Task<IReadOnlyList<string>> CreateAsync(string fullName, string email, string? password, bool emailConfirmed)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            EmailConfirmed = emailConfirmed
        };

        var result = password is null
            ? await userManager.CreateAsync(user)
            : await userManager.CreateAsync(user, password);
        return result.Succeeded ? [] : result.Errors.Select(error => $"{error.Code}: {error.Description}").ToArray();
    }

    private static UserResponse ToResponse(ApplicationUser user) => new(user.Id, user.FullName, user.Email ?? string.Empty);
}
