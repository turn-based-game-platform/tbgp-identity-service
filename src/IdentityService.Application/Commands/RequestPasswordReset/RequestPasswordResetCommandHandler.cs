using MediatR;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasswordReset;

public sealed class RequestPasswordResetCommandHandler(
    IAccountService accounts,
    IPlayerProfileRepository profiles,
    IOptions<AuthOptions> options,
    TimeProvider clock)
    : IRequestHandler<RequestPasswordResetCommand, Result>
{
    public async Task<Result> Handle(RequestPasswordResetCommand cmd, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cmd.Email))
        {
            return Result.Success();
        }

        // Any account that can sign in once its password is set — an unconfirmed one too, which the reset confirms (the link
        // proves the mailbox: an address someone registered before its owner passes to the owner) — with a player — a
        // deactivated one has none here (the query filter hides it) — and not banned.
        var account = await accounts.FindAccountAsync(cmd.Email, ct);
        if (account is null)
        {
            return Result.Success();
        }

        var profile = await profiles.GetByIdAsync(account.UserId, ct);
        if (profile is null || profile.IsBanned)
        {
            return Result.Success();
        }

        // To the address the account registered, not to however the request spelled it; within the cooldown nothing goes
        // out, and the answer stays the same.
        var token = await accounts.GeneratePasswordResetTokenAsync(account.UserId, ct);
        profile.RequestPasswordReset(
            account.Email, token, cmd.ReturnUrl, options.Value.PasswordResetEmailCooldown, clock.GetUtcNow().UtcDateTime);
        return Result.Success();
    }
}
