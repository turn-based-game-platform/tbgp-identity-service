using MediatR;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyRemoval;

/// <summary>
/// Asks to remove one of the account's passkeys: a new request — the earlier one's link no longer works — and a link to
/// the account's own address, whose page removes the key; refused within the cooldown.
/// </summary>
public sealed class RequestPasskeyRemovalCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    IAccountPasskeys passkeys,
    IOptions<AuthOptions> options,
    TimeProvider clock)
    : IRequestHandler<RequestPasskeyRemovalCommand, Result>
{
    public async Task<Result> Handle(RequestPasskeyRemovalCommand cmd, CancellationToken ct)
    {
        var profile = await profiles.GetByIdAsync(cmd.AccountId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.AccountId);
        }

        if (!cmd.SignedInWithAPasskey && await passkeys.ChangeTakesAPasskeyAsync(cmd.AccountId, ct))
        {
            return DomainErrors.Account.PasskeyChangeNeedsAPasskey();
        }

        if (await passkeys.FindAsync(cmd.AccountId, cmd.PasskeyId, ct) is null)
        {
            return DomainErrors.Account.PasskeyNotFound();
        }

        var requestId = GuidV7.NewGuid();
        var token = await passkeys.GenerateChangeTokenAsync(cmd.AccountId, PasskeyChanges.RemovalPurpose(requestId, cmd.PasskeyId), ct);
        return profile.RequestPasskeyRemoval(
            requestId, await accounts.GetEmailAsync(cmd.AccountId, ct), cmd.PasskeyId, token,
            options.Value.PasskeyChangeEmailCooldown, clock.GetUtcNow().UtcDateTime);
    }
}
