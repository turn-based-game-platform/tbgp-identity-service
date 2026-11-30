using MediatR;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestEmailChange;

/// <summary>
/// Asks for the link that changes the account's e-mail address, once its current password is given: the link goes to the
/// new address, which proves it, and the address changes only when it is followed. An address another account holds is
/// answered as a free one and gets nothing; one link per account within the cooldown, whatever the address.
/// </summary>
public sealed class RequestEmailChangeCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    IOptions<AuthOptions> options,
    TimeProvider clock)
    : IRequestHandler<RequestEmailChangeCommand, Result>
{
    public async Task<Result> Handle(RequestEmailChangeCommand cmd, CancellationToken ct)
    {
        var profile = await profiles.GetByIdAsync(cmd.AccountId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.AccountId);
        }

        // The password first: the address is the key to the account — a reset goes to it — so a sign-in left in someone
        // else's browser may not take it.
        var password = await accounts.CheckPasswordAsync(cmd.AccountId, cmd.CurrentPassword, ct);
        if (password.IsFailure)
        {
            return password;
        }

        var holder = await accounts.FindAccountIdByEmailAsync(cmd.NewEmail, ct);
        if (holder == cmd.AccountId)
        {
            return DomainErrors.Account.EmailUnchanged();
        }

        var cooldown = options.Value.EmailChangeEmailCooldown;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return holder is null
            ? profile.RequestEmailChange(
                cmd.NewEmail, await accounts.GenerateEmailChangeTokenAsync(cmd.AccountId, cmd.NewEmail, ct), cooldown, nowUtc)
            : profile.RequestEmailChangeToTakenAddress(cooldown, nowUtc);
    }
}
