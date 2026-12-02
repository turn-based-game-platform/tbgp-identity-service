using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Abstractions;

/// <summary>
/// Abstraction over the ASP.NET Core Identity account system. Keeps the Application
/// layer free of Identity-specific types (UserManager, IdentityUser). Implemented in
/// Infrastructure.
/// </summary>
public interface IAccountService
{
    /// <summary>
    /// Creates a new account, its address unconfirmed (<see cref="AccountCreated"/>) — or, when another account holds the
    /// address, creates nothing and names that account (<see cref="AddressHeld"/>), at the cost of a free address: the
    /// password is checked and hashed either way. Does not create the product <see cref="Domain.Entities.PlayerProfile"/> —
    /// that is the caller's responsibility. A password the account system refuses is a failure.
    /// </summary>
    Task<Result<Registration>> RegisterAsync(string email, string password, CancellationToken ct = default);

    /// <summary>
    /// Generates an email confirmation token for the given user. It stays valid for its lifetime, until the
    /// email is confirmed or a new token is issued with <see cref="RenewEmailConfirmationTokenAsync"/>.
    /// </summary>
    Task<Result<string>> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Issues a fresh email confirmation token and invalidates every one issued before it.
    /// </summary>
    Task<Result<string>> RenewEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default);

    /// <summary>The account behind an address that still waits for confirmation, if there is one.</summary>
    Task<UnconfirmedAccount?> FindUnconfirmedAccountAsync(string email, CancellationToken ct = default);

    /// <summary>
    /// Confirms the user's email using the given token. An address already confirmed stays confirmed whatever
    /// the token, so opening the link again (or a mail scanner opening it first) is harmless.
    /// </summary>
    Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default);

    /// <summary>
    /// Validates login credentials given from the client <paramref name="network"/> and returns the user ID on success.
    /// Enforces the full login gate: correct password, the pair of the account and the network not locked (too many wrong
    /// passwords from it — answered as a wrong password; a wrong one counts for the pair), not banned, not deactivated,
    /// email confirmed.
    /// </summary>
    Task<Result<Guid>> ValidateLoginAsync(string email, string password, string network, CancellationToken ct = default);

    /// <summary>The account behind an address, confirmed or not, if there is one — an address is one account's at most.</summary>
    Task<RegisteredAccount?> FindAccountAsync(string email, CancellationToken ct = default);

    /// <summary>
    /// A password reset token for the account — it lives its own lifetime, and dies with the account's security stamp
    /// (a reset changes it), so a link works once.
    /// </summary>
    Task<string> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Whether the token resets this account's password now: it exists, it is not expired, the stamp is the same.</summary>
    Task<bool> IsPasswordResetTokenValidAsync(Guid userId, string token, CancellationToken ct = default);

    /// <summary>
    /// Sets the account's password by a reset token, under a new security stamp — every sign-in of the account here ends,
    /// and the token with it — and lifts every lock of its pairs: owning the mailbox proved the account, and confirms its address if it
    /// was not (an address someone registered before its owner passes to the owner). The new password may not be the
    /// current one; a token that does not reset this account's password is <c>Account.InvalidResetLink</c>, checked first.
    /// </summary>
    Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default);

    /// <summary>The account's e-mail address; the account must exist.</summary>
    Task<string> GetEmailAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Changes the account's password once its current one is given from the client <paramref name="network"/>, under a new
    /// security stamp — the account's other sign-ins here end with it. A wrong current password counts for the pair of the
    /// account and the network, as at the sign-in, and a locked pair is answered as a wrong current password.
    /// </summary>
    Task<Result> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, string network, CancellationToken ct = default);

    /// <summary>
    /// Checks the account's current password given from the client <paramref name="network"/> as
    /// <see cref="ChangePasswordAsync"/> does: a wrong one counts for the pair, as at the sign-in, and a locked pair is
    /// answered as a wrong one (<c>Account.CurrentPasswordWrong</c>).
    /// </summary>
    Task<Result> CheckPasswordAsync(Guid userId, string password, string network, CancellationToken ct = default);

    /// <summary>
    /// A token that changes the account's e-mail address to <paramref name="newEmail"/> — bound to that address and to the
    /// account's security stamp (a change of either kills it), living a confirmation link's lifetime.
    /// </summary>
    Task<string> GenerateEmailChangeTokenAsync(Guid userId, string newEmail, CancellationToken ct = default);

    /// <summary>Whether the token changes this account's address to <paramref name="newEmail"/> now.</summary>
    Task<bool> IsEmailChangeTokenValidAsync(Guid userId, string newEmail, string token, CancellationToken ct = default);

    /// <summary>
    /// Changes the account's e-mail address to <paramref name="newEmail"/> by its token — confirmed, under a new security
    /// stamp, so every sign-in of the account here ends, and every other link with them. A token that does not change this
    /// account's address to it, or an address another account took meanwhile, is <c>Account.InvalidEmailChangeLink</c>.
    /// </summary>
    Task<Result> ChangeEmailAsync(Guid userId, string newEmail, string token, CancellationToken ct = default);

    /// <summary>
    /// Gives the account to <paramref name="newEmail"/> by the operator's command: the address set and confirmed under a new
    /// security stamp (every sign-in here ends), every lock of its pairs lifted, every passkey removed. The caller checked the address is
    /// no other account's; the account must exist.
    /// </summary>
    Task RecoverAsync(Guid userId, string newEmail, CancellationToken ct = default);

    /// <summary>
    /// Gives the account its previous address back by a change's way back: the address set and confirmed, the new password
    /// (the account system's rule; the caller checked the account's names), a new security stamp, every lock of its pairs lifted, every
    /// passkey but <paramref name="keptPasskeyIds"/> (base64url) removed. A password the account system refuses is a failure.
    /// </summary>
    Task<Result> RevertEmailAsync(
        Guid userId, string previousEmail, string newPassword, IReadOnlyCollection<string> keptPasskeyIds, CancellationToken ct = default);

    /// <summary>Revokes every token issued to the account: an app's refresh token is refused from then on.</summary>
    Task RevokeTokensAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Ends every sign-in here of the account at once — a new security stamp, which the sign-in cookie is checked against
    /// at every use: its access was taken away (banned, closed), so its own account's pages close to it too.
    /// </summary>
    Task EndSignInsAsync(Guid userId, CancellationToken ct = default);

    /// <summary>The account's place in the platform's roles, read from the account system at the time of the call.</summary>
    Task<AccountRole> GetRoleAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Gives the account the admin role or takes it away; holding it already (or not) is no change. The caller has
    /// decided the account may change — this only writes it.
    /// </summary>
    Task SetAdminAsync(Guid userId, bool isAdmin, CancellationToken ct = default);
}

/// <summary>An account waiting for its email confirmation, with the address it registered.</summary>
public sealed record UnconfirmedAccount(Guid UserId, string Email);

/// <summary>An account, with the address it registered.</summary>
public sealed record RegisteredAccount(Guid UserId, string Email);

/// <summary>What a registration made of its address (<see cref="IAccountService.RegisterAsync"/>).</summary>
public abstract record Registration;

/// <summary>A new account, its address unconfirmed, under <paramref name="AccountId"/>.</summary>
/// <param name="AccountId">The new account's id — its player's too.</param>
public sealed record AccountCreated(Guid AccountId) : Registration;

/// <summary>Nothing made: the address is <paramref name="Holder"/>'s already.</summary>
/// <param name="Holder">The account holding the address, with the address as it registered it.</param>
public sealed record AddressHeld(RegisteredAccount Holder) : Registration;
