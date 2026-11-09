using Microsoft.Extensions.Logging;

namespace TurnBasedGame.IdentityService.Application.Logging;

/// <summary>
/// The business events of an account, for operations (source-generated, <c>[LoggerMessage]</c>): a ban, its lifting, a
/// deactivation, a reactivation, the admin role granted or taken. A line names its target by the profile id and the
/// account id; who acted is the request's own <c>UserId</c>, which the platform's log enricher adds to every line of
/// a request; that the command went through is the platform's own line (<c>LoggingBehavior</c>). The ban reason is an
/// admin's free text, kept on the profile and shown in the admin registry, and never logged. A line is written before
/// the command commits; a commit that fails after it is logged as the command's failure, next in the same trace. These
/// lines are not the audit — the journal of admin actions is a product feature of its own.
/// </summary>
public static partial class AccountLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) banned")]
    public static partial void PlayerBanned(ILogger logger, Guid playerId, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) unbanned")]
    public static partial void PlayerUnbanned(ILogger logger, Guid playerId, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) deactivated by an admin")]
    public static partial void PlayerDeactivated(ILogger logger, Guid playerId, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) deactivated their own account")]
    public static partial void AccountDeactivated(ILogger logger, Guid playerId, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) reactivated")]
    public static partial void PlayerReactivated(ILogger logger, Guid playerId, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) granted the admin role")]
    public static partial void AdminRoleGranted(ILogger logger, Guid playerId, Guid targetUserId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Player {PlayerId} (user {TargetUserId}) lost the admin role")]
    public static partial void AdminRoleRevoked(ILogger logger, Guid playerId, Guid targetUserId);
}
