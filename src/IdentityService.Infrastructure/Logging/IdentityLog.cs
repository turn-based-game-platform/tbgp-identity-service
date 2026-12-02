using Microsoft.Extensions.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Logging;

/// <summary>
/// The service's own log lines, source-generated (<c>[LoggerMessage]</c>). A line names accounts by their id, never by
/// their e-mail, and never carries content — a link of an email holds a token. Support finds an email by the account id
/// and the time of the consumer's line (the provider's dashboard shows the address); the provider's id of the email is a
/// Debug line. The account a line is about is its <c>TargetUserId</c>: <c>UserId</c> is the request's caller, which the
/// platform adds to every line.
/// </summary>
internal static partial class IdentityLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Confirmation email sent for user {TargetUserId}")]
    public static partial void ConfirmationEmailSent(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Password reset email sent for user {TargetUserId}")]
    public static partial void PasswordResetEmailSent(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Password reset notice sent for user {TargetUserId}")]
    public static partial void PasswordResetNoticeSent(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail change link sent for user {TargetUserId}")]
    public static partial void EmailChangeEmailSent(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail change notice sent for user {TargetUserId}")]
    public static partial void EmailChangeNoticeSent(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Address attempt notice sent for user {TargetUserId}")]
    public static partial void AddressAttemptNoticeSent(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Passkey change link sent for user {TargetUserId}")]
    public static partial void PasskeyChangeEmailSent(ILogger logger, Guid targetUserId);

    // A Debug detail: the consumer's line, naming the account, is the one line of a sent email.
    [LoggerMessage(Level = LogLevel.Debug, Message = "The email provider accepted the email {Template} {ProviderEmailId}")]
    public static partial void ProviderAccepted(ILogger logger, string template, Guid providerEmailId);

    // Warnings, both: the consumer retries the email on its ladder, and the bus logs the failure that is final, once.
    [LoggerMessage(Level = LogLevel.Warning, Message = "The email provider refused the email {Template}: {Reason}")]
    public static partial void ProviderRefused(ILogger logger, string template, string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The email provider did not answer the email {Template}: {Reason}")]
    public static partial void ProviderUnavailable(ILogger logger, string template, string reason);

    // The sign-in's security lines: each refusal says why, naming the account it was for; the client's address is the
    // request line's, in the same trace. A refused proof — a password, an address, a key — is a Warning: few at this
    // platform's size, each worth a look; an account not confirmed yet is a newcomer's way, Information.
    [LoggerMessage(Level = LogLevel.Warning, Message = "A sign-in named an address no account holds")]
    public static partial void SignInNamedNoAccount(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A wrong password for account {TargetUserId}")]
    public static partial void PasswordWrong(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {TargetUserId} locked out of a client network until {LockedUntilUtc}: a row of wrong passwords")]
    public static partial void PairLocked(ILogger logger, Guid targetUserId, DateTime lockedUntilUtc);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A password for account {TargetUserId} refused unchecked: its client network is locked out")]
    public static partial void PasswordWhileLocked(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A passkey's sign-in refused: the device's answer did not hold")]
    public static partial void PasskeyRefused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Banned account {TargetUserId} refused")]
    public static partial void BannedAccountRefused(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deactivated account {TargetUserId} refused")]
    public static partial void DeactivatedAccountRefused(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} refused: its address is not confirmed")]
    public static partial void UnconfirmedAccountRefused(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejecting the refresh token of user {TargetUserId}: no longer allowed {Scopes}")]
    public static partial void RefreshRejectedScopes(ILogger logger, Guid targetUserId, string scopes);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded role {Role}")]
    public static partial void RoleSeeded(ILogger logger, string role);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The platform has its owner already; the configured owner is not seeded")]
    public static partial void OwnerAlreadyThere(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "No owner is configured; the owner is not seeded")]
    public static partial void NoOwnerConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded the owner, user {TargetUserId}")]
    public static partial void OwnerSeeded(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded OpenIddict scope {Scope}")]
    public static partial void ScopeSeeded(ILogger logger, string scope);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded OpenIddict client {ClientId}")]
    public static partial void ClientSeeded(ILogger logger, string clientId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Brought OpenIddict client {ClientId} up to its settings")]
    public static partial void ClientUpdated(ILogger logger, string clientId);
}
