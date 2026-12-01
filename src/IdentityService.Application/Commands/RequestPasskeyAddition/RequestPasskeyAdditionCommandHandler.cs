using MediatR;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyAddition;

/// <summary>
/// Asks to add a passkey: a new request — the earlier one's link no longer works — and a link to the account's own address,
/// whose page makes the key; refused past <see cref="Passkeys.MaxPerAccount"/> keys and within the cooldown.
/// </summary>
public sealed class RequestPasskeyAdditionCommandHandler(
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    IAccountPasskeys passkeys,
    IOptions<AuthOptions> options,
    TimeProvider clock)
    : IRequestHandler<RequestPasskeyAdditionCommand, Result>
{
    public async Task<Result> Handle(RequestPasskeyAdditionCommand cmd, CancellationToken ct)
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

        if ((await passkeys.ListAsync(cmd.AccountId, ct)).Count >= Passkeys.MaxPerAccount)
        {
            return DomainErrors.Account.TooManyPasskeys();
        }

        var requestId = GuidV7.NewGuid();
        var token = await passkeys.GenerateChangeTokenAsync(cmd.AccountId, PasskeyChanges.AdditionPurpose(requestId), ct);
        return profile.RequestPasskeyAddition(
            requestId, await accounts.GetEmailAsync(cmd.AccountId, ct), token,
            options.Value.PasskeyChangeEmailCooldown, clock.GetUtcNow().UtcDateTime);
    }
}
