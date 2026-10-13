using Microsoft.AspNetCore.Identity;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// ASP.NET Core Identity implementation of <see cref="IAccountService"/>.
/// </summary>
public sealed class AccountService(UserManager<IdentityUser<Guid>> userManager) : IAccountService
{
    public async Task<Result<Guid>> RegisterAsync(string email, string password, CancellationToken ct = default)
    {
        var user = new IdentityUser<Guid>
        {
            Id = GuidV7.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(user, password);
        if (result.Succeeded)
        {
            return Result<Guid>.Success(user.Id);
        }

        if (result.Errors.Any(e => e.Code == "DuplicateUserName" || e.Code == "DuplicateEmail"))
        {
            return DomainErrors.Account.EmailAlreadyExists(email);
        }

        return Result<Guid>.Failure(result.Errors.Select(e =>
            new Error($"Account.{e.Code}", e.Description)).ToList());
    }
}