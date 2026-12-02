using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RemovePasskey;

/// <summary>
/// Removes a key by its emailed link and ends whatever the account was signed in with elsewhere — the key may have been
/// someone else's — in one transaction: the key gone under a new security stamp (the sign-ins here end), the account's
/// tokens revoked, and the event on which the apps end their sessions and the hub its connections.
/// </summary>
public sealed class RemovePasskeyCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    IAccountPasskeys passkeys,
    ILogger<RemovePasskeyCommandHandler> logger)
    : IRequestHandler<RemovePasskeyCommand, Result>
{
    public async Task<Result> Handle(RemovePasskeyCommand cmd, CancellationToken ct)
    {
        // Held before the profile is read: the link posted twice at once runs once, the second finding it spent.
        await profiles.HoldCredentialsAsync(cmd.AccountId, ct);
        var profile = await profiles.GetByIdAsync(cmd.AccountId, ct);
        if (profile?.PasskeyChangeRequestId is not { } requestId
            || !await passkeys.IsChangeTokenValidAsync(cmd.AccountId, PasskeyChanges.RemovalPurpose(requestId, cmd.PasskeyId), cmd.Token, ct)
            || await passkeys.FindAsync(cmd.AccountId, cmd.PasskeyId, ct) is null)
        {
            return DomainErrors.Account.InvalidPasskeyLink();
        }

        // The link holds, and is kept: signed in with a key, the person may carry it out.
        if (!cmd.SignedInWithAPasskey && await passkeys.ChangeTakesAPasskeyAsync(cmd.AccountId, ct))
        {
            return DomainErrors.Account.PasskeyChangeNeedsAPasskey();
        }

        await passkeys.RemoveAsync(cmd.AccountId, cmd.PasskeyId, ct);
        await accounts.RevokeTokensAsync(cmd.AccountId, ct);
        profile.PasskeyRemoved();
        AccountLog.PasskeyRemoved(logger, cmd.AccountId);
        return Result.Success();
    }
}
