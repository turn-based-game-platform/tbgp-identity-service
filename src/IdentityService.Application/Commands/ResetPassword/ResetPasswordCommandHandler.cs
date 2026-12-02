using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ResetPassword;

/// <summary>
/// Sets a forgotten password by an emailed link and ends whatever the account was signed in with, in one transaction: the
/// new password under a new security stamp (the sign-ins here end, the link with them), the account's tokens revoked, the
/// event on which the apps end their sessions and the hub its connections, and the email telling the account so.
/// </summary>
public sealed class ResetPasswordCommandHandler(
    IPlayerProfileRepository repository,
    IAccountService accounts,
    ILogger<ResetPasswordCommandHandler> logger)
    : IRequestHandler<ResetPasswordCommand, Result>
{
    public async Task<Result> Handle(ResetPasswordCommand cmd, CancellationToken ct)
    {
        // The link first: until it holds, nothing about the account is said — not even what its password may not hold.
        // An account deactivated since the link was sent is a link that does not work. Held before the profile is read: the
        // link posted twice at once runs once, the second finding it spent.
        await repository.HoldCredentialsAsync(cmd.AccountId, ct);
        var profile = await repository.GetByIdAsync(cmd.AccountId, ct);
        if (profile is null || !await accounts.IsPasswordResetTokenValidAsync(cmd.AccountId, cmd.Token, ct))
        {
            return DomainErrors.Account.InvalidResetLink();
        }

        // The account's own names: its nickname here, its e-mail address in the account system.
        var email = await accounts.GetEmailAsync(cmd.AccountId, ct);
        if (Passwords.HoldsTheAccountsName(cmd.NewPassword, email, profile.Nickname))
        {
            return DomainErrors.Account.PasswordHoldsName();
        }

        var reset = await accounts.ResetPasswordAsync(cmd.AccountId, cmd.Token, cmd.NewPassword, ct);
        if (reset.IsFailure)
        {
            return reset;
        }

        await accounts.RevokeTokensAsync(cmd.AccountId, ct);

        // The reset confirmed the address if it was not: the player is there for the others from now on — no cache entry
        // to evict, as a profile players cannot see is never cached (PublicProfiles).
        profile.Activate();
        profile.PasswordReset(email);
        AccountLog.PasswordReset(logger, cmd.AccountId);
        return Result.Success();
    }
}
