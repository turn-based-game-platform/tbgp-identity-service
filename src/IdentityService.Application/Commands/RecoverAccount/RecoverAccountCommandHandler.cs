using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RecoverAccount;

/// <summary>
/// The recovery in one transaction: the address the account's, confirmed, under a new stamp (every sign-in here ends), its
/// keys removed, every token revoked, the event on which the apps end its sessions and the hub its connections, and the
/// link setting a new password, bound to the new stamp. A closed account is reactivated first, by an admin; an address
/// another account holds is refused.
/// </summary>
public sealed class RecoverAccountCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    TimeProvider clock,
    ILogger<RecoverAccountCommandHandler> logger)
    : IRequestHandler<RecoverAccountCommand, Result>
{
    public async Task<Result> Handle(RecoverAccountCommand cmd, CancellationToken ct)
    {
        var profile = await profiles.GetByIdAsync(cmd.AccountId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.AccountId);
        }

        if (await accounts.FindAccountAsync(cmd.NewEmail, ct) is { } holder && holder.UserId != cmd.AccountId)
        {
            return DomainErrors.Account.AddressHeld();
        }

        await accounts.RecoverAsync(cmd.AccountId, cmd.NewEmail, ct);
        await accounts.RevokeTokensAsync(cmd.AccountId, ct);
        var token = await accounts.GeneratePasswordResetTokenAsync(cmd.AccountId, ct);

        // It activates the player; a profile players cannot see is never cached (PublicProfiles), so no entry to evict.
        profile.Recovered(cmd.NewEmail, token, clock.GetUtcNow().UtcDateTime);
        AccountLog.AccountRecovered(logger, cmd.AccountId);
        return Result.Success();
    }
}
