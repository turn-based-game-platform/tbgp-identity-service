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
    /// Creates a new user account (email unconfirmed) and returns its ID. Does not
    /// create the product <see cref="Domain.Entities.PlayerProfile"/> — that is the
    /// caller's responsibility.
    /// </summary>
    Task<Result<Guid>> RegisterAsync(string email, string password, CancellationToken ct = default);

    /// <summary>
    /// Generates a one-time email confirmation token for the given user.
    /// </summary>
    Task<Result<string>> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Confirms the user's email using the given token.
    /// </summary>
    Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default);

    /// <summary>
    /// Validates login credentials and returns the user ID on success. Enforces the
    /// full login gate: correct password, not banned, email confirmed.
    /// </summary>
    Task<Result<Guid>> ValidateLoginAsync(string email, string password, CancellationToken ct = default);
}
