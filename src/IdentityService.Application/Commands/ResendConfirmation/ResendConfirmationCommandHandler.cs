using MediatR;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ResendConfirmation;

public sealed class ResendConfirmationCommandHandler(
    IAccountService accountService,
    IPlayerProfileRepository profiles,
    IOptions<AuthOptions> options,
    TimeProvider clock)
    : IRequestHandler<ResendConfirmationCommand, Result>
{
    public async Task<Result> Handle(ResendConfirmationCommand cmd, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cmd.Email))
        {
            return Result.Success();
        }

        var account = await accountService.FindUnconfirmedAccountAsync(cmd.Email, ct);
        if (account is null)
        {
            return Result.Success();
        }

        // A deactivated account has no profile here (the query filter hides it); a banned one gets nothing either.
        // The cooldown is checked before the token is renewed: within it the links already sent keep working.
        var cooldown = options.Value.ConfirmationEmailCooldown;
        var now = clock.GetUtcNow().UtcDateTime;
        var profile = await profiles.GetByUserIdAsync(account.UserId, ct);
        if (profile is null || profile.IsBanned || profile.IsConfirmationEmailCoolingDown(cooldown, now))
        {
            return Result.Success();
        }

        var token = await accountService.RenewEmailConfirmationTokenAsync(account.UserId, ct);
        if (token.IsFailure)
        {
            return Result.Success();
        }

        // To the address the account registered, not to however the request spelled it.
        return profile.RequestEmailConfirmation(account.Email, token.Value, cmd.ReturnUrl, cooldown, now);
    }
}
