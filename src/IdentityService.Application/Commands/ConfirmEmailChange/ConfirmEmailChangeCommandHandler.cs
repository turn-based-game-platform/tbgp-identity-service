using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ConfirmEmailChange;

/// <summary>
/// Changes the account's e-mail address by its emailed link and ends whatever the account was signed in with elsewhere, in
/// one transaction: the new address, confirmed, under a new security stamp (the sign-ins here end, the other links with
/// them), the account's tokens revoked, the event on which the apps end their sessions and the hub its connections, and the
/// email telling the previous address.
/// </summary>
public sealed class ConfirmEmailChangeCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    ILogger<ConfirmEmailChangeCommandHandler> logger)
    : IRequestHandler<ConfirmEmailChangeCommand, Result>
{
    public async Task<Result> Handle(ConfirmEmailChangeCommand cmd, CancellationToken ct)
    {
        // An account deactivated since the link was sent is a link that does not work.
        var profile = await profiles.GetByIdAsync(cmd.AccountId, ct);
        if (profile is null)
        {
            return DomainErrors.Account.InvalidEmailChangeLink();
        }

        var previousEmail = await accounts.GetEmailAsync(cmd.AccountId, ct);
        var changed = await accounts.ChangeEmailAsync(cmd.AccountId, cmd.NewEmail, cmd.Token, ct);
        if (changed.IsFailure)
        {
            return changed;
        }

        await accounts.RevokeTokensAsync(cmd.AccountId, ct);
        profile.EmailChanged(previousEmail, cmd.NewEmail);
        AccountLog.EmailChanged(logger, cmd.AccountId);
        return Result.Success();
    }
}
