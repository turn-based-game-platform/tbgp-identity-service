using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ChangePassword;

/// <summary>
/// Changes the account's password and ends whatever it was signed in with elsewhere, in one transaction: the new password
/// under a new security stamp (this service's other sign-ins end with it), the account's tokens revoked (the apps' refresh
/// tokens), and the event on which the apps end their sessions and the hub its connections.
/// </summary>
public sealed class ChangePasswordCommandHandler(
    IPlayerProfileRepository repository,
    IAccountService accounts,
    ILogger<ChangePasswordCommandHandler> logger)
    : IRequestHandler<ChangePasswordCommand, Result>
{
    public async Task<Result> Handle(ChangePasswordCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.AccountId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.AccountId);
        }

        // The account's own names: its nickname here, its e-mail address in the account system.
        if (Passwords.HoldsTheAccountsName(cmd.NewPassword, await accounts.GetEmailAsync(cmd.AccountId, ct), profile.Nickname))
        {
            return DomainErrors.Account.PasswordHoldsName();
        }

        var changed = await accounts.ChangePasswordAsync(cmd.AccountId, cmd.CurrentPassword, cmd.NewPassword, cmd.ClientNetwork, ct);
        if (changed.IsFailure)
        {
            return changed;
        }

        await accounts.RevokeTokensAsync(cmd.AccountId, ct);
        profile.CredentialsChanged();
        AccountLog.PasswordChanged(logger, cmd.AccountId);
        return Result.Success();
    }
}
