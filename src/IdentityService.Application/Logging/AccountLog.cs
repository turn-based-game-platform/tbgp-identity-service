using Microsoft.Extensions.Logging;

namespace TurnBasedGame.IdentityService.Application.Logging;

/// <summary>
/// The business events of an account, for operations (source-generated, <c>[LoggerMessage]</c>). A line names its target
/// <c>TargetUserId</c>, by the account's id (a player's id is its account's); who acted is the request's own
/// <c>UserId</c>, which the platform's log enricher adds to every line of a request. The ban reason (an admin's free
/// text) and a display name (personal data) are never logged. A line is written before the command commits; a commit
/// that fails after it is logged as the command's failure, next in the same trace.
/// </summary>
public static partial class AccountLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} banned")]
    public static partial void PlayerBanned(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} unbanned")]
    public static partial void PlayerUnbanned(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} deactivated by an admin")]
    public static partial void PlayerDeactivated(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} deactivated by its owner")]
    public static partial void AccountDeactivated(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} reactivated")]
    public static partial void PlayerReactivated(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} granted the admin role")]
    public static partial void AdminRoleGranted(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} lost the admin role")]
    public static partial void AdminRoleRevoked(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} changed its password")]
    public static partial void PasswordChanged(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} reset its password by an emailed link")]
    public static partial void PasswordReset(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} accounts never confirmed in their lifetime")]
    public static partial void UnconfirmedAccountsRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} changed its e-mail address")]
    public static partial void EmailChanged(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {TargetUserId} took its previous e-mail address back by the change's link: every sign-in ended")]
    public static partial void EmailReverted(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} ways back of e-mail changes past their lifetime")]
    public static partial void EmailRevertsRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Forgot {Count} pairs of an account and a network, their last wrong password long past")]
    public static partial void PasswordLockoutsForgotten(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {TargetUserId} recovered by the operator's command: a new address, every sign-in ended, its keys removed")]
    public static partial void AccountRecovered(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} added a passkey")]
    public static partial void PasskeyAdded(ILogger logger, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Account {TargetUserId} removed a passkey")]
    public static partial void PasskeyRemoved(ILogger logger, Guid targetUserId);
}
