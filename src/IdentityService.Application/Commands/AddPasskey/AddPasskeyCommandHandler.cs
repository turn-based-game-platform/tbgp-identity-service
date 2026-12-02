using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.AddPasskey;

/// <summary>
/// Adds the key the browser made, once the emailed link holds: the request is carried out and its link works no more. A
/// key the ceremony did not make keeps the link, so the person may try again.
/// </summary>
public sealed class AddPasskeyCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountPasskeys passkeys,
    ILogger<AddPasskeyCommandHandler> logger)
    : IRequestHandler<AddPasskeyCommand, Result>
{
    public async Task<Result> Handle(AddPasskeyCommand cmd, CancellationToken ct)
    {
        var profile = await profiles.GetByIdAsync(cmd.AccountId, ct);
        if (profile?.PasskeyChangeRequestId is not { } requestId
            || !await passkeys.IsChangeTokenValidAsync(cmd.AccountId, PasskeyChanges.AdditionPurpose(requestId), cmd.Token, ct))
        {
            return DomainErrors.Account.InvalidPasskeyLink();
        }

        // The link holds, and is kept: signed in with a key, the person may carry it out.
        if (!cmd.SignedInWithAPasskey && await passkeys.ChangeTakesAPasskeyAsync(cmd.AccountId, ct))
        {
            return DomainErrors.Account.PasskeyChangeNeedsAPasskey();
        }

        if ((await passkeys.ListAsync(cmd.AccountId, ct)).Count >= Passkeys.MaxPerAccount)
        {
            return DomainErrors.Account.TooManyPasskeys();
        }

        // Two posts of the link at once both pass the checks above; the second then waits on the account's row the first
        // updates here, and Identity's concurrency stamp refuses it once the first commits — the link works once.
        var added = await passkeys.AddAsync(cmd.AccountId, cmd.CredentialJson, Passkeys.Name(cmd.Name), ct);
        if (added.IsFailure)
        {
            return added;
        }

        profile.PasskeyAdded();
        AccountLog.PasskeyAdded(logger, cmd.AccountId);
        return Result.Success();
    }
}
