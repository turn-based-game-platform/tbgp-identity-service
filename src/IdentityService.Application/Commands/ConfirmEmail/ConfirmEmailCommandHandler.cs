using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;

/// <summary>
/// Confirms the account's e-mail and activates its profile, in one transaction (the command's): from then on other
/// players see it. A deactivated account is activated too, so a later reactivation shows it as it should.
/// </summary>
public sealed class ConfirmEmailCommandHandler(IAccountService accountService, IPlayerProfileRepository profiles)
    : IRequestHandler<ConfirmEmailCommand, Result>
{
    public async Task<Result> Handle(ConfirmEmailCommand cmd, CancellationToken ct)
    {
        var confirmed = await accountService.ConfirmEmailAsync(cmd.UserId, cmd.Token, ct);
        if (confirmed.IsFailure)
        {
            return confirmed;
        }

        var profile = await profiles.GetByIdIncludingDeactivatedAsync(cmd.UserId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.UserId);
        }

        // No cache entry to evict: a profile players cannot see is never cached (PublicProfiles).
        profile.Activate();
        return Result.Success();
    }
}
