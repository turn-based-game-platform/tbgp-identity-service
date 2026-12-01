using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Abstractions;

/// <summary>
/// The emails this service sends, one method each: what an email carries is the caller's, how it is made and sent — the
/// provider and its templates — is the implementation's (Infrastructure). A failed send throws, so its consumer retries it.
/// </summary>
public interface IEmailSender
{
    /// <summary>The email confirmation message, carrying the given confirmation URL.</summary>
    Task SendConfirmationAsync(string email, string confirmationUrl, CancellationToken ct = default);

    /// <summary>The password reset message, carrying the link that sets a new password.</summary>
    Task SendPasswordResetAsync(string email, string resetUrl, CancellationToken ct = default);

    /// <summary>The message that tells an account its password was reset, carrying where to start again if it was not its owner.</summary>
    Task SendPasswordResetNoticeAsync(string email, string forgotPasswordUrl, CancellationToken ct = default);

    /// <summary>The message to a new address of an account, carrying the link that makes it the account's.</summary>
    Task SendEmailChangeAsync(string email, string confirmationUrl, CancellationToken ct = default);

    /// <summary>
    /// The message that tells an account's previous address it was changed, naming the new one as given (masked), and
    /// carrying the link that gives the previous address back if it was not its owner.
    /// </summary>
    Task SendEmailChangeNoticeAsync(string email, string newEmail, string revertUrl, CancellationToken ct = default);

    /// <summary>The message carrying the link whose page adds a passkey to the account.</summary>
    Task SendPasskeyAdditionAsync(string email, string confirmationUrl, CancellationToken ct = default);

    /// <summary>The message carrying the link whose page removes one of the account's passkeys.</summary>
    Task SendPasskeyRemovalAsync(string email, string confirmationUrl, CancellationToken ct = default);

    /// <summary>
    /// The message that tells an account someone tried to take its address — <paramref name="attempt"/> — carrying where to
    /// set a new password if it was its owner who forgot it.
    /// </summary>
    Task SendAddressAttemptNoticeAsync(string email, AddressAttempt attempt, string forgotPasswordUrl, CancellationToken ct = default);
}
