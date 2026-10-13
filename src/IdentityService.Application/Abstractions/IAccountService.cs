using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Abstractions;

/// <summary>
/// Abstraction over the ASP.NET Core Identity account system. Keeps the Application
/// layer free of Identity-specific types (UserManager, IdentityUser). Implemented in
/// Infrastructure.
/// </summary>
public interface IAccountService
{
    /// <summary>
    /// Creates a new user account and returns its ID. Does not create the product
    /// <see cref="Domain.Entities.PlayerProfile"/> — that is the caller's responsibility.
    /// </summary>
    Task<Result<Guid>> RegisterAsync(string email, string password, CancellationToken ct = default);
}