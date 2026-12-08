using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.SetAdminRole;

/// <summary>
/// Writes the role and the admin badge together, so other players see the change at once instead of at the target's
/// next sign-in. The owner's rights never change here, and a banned or deactivated player is not made an admin. A taken
/// role ends the target's admin sessions at once: the badge going to false raises the event of rights revoked
/// (<see cref="PlayerProfile.SetAdmin"/>); a refresh refuses the admin scope as well.
/// </summary>
public sealed class SetAdminRoleCommandHandler(
    IPlayerProfileRepository repository,
    IAccountService accounts,
    ICacheEvictionCollector cacheEviction,
    ILogger<SetAdminRoleCommandHandler> logger)
    : IRequestHandler<SetAdminRoleCommand, Result>
{
    public async Task<Result> Handle(SetAdminRoleCommand cmd, CancellationToken ct)
    {
        // A deactivated admin can still lose the role, so the profile is looked up past the soft-delete filter.
        var profile = await repository.GetByIdIncludingDeactivatedAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        var role = await accounts.GetRoleAsync(profile.Id, ct);
        if (role == AccountRole.Owner)
        {
            return DomainErrors.Roles.OwnerFixed(profile.Id);
        }

        // Admin rights are only a confirmed, active account's: one nobody has proven the address of is no one's yet.
        if (cmd.IsAdmin && (!profile.IsActivated || profile.IsBanned || profile.IsDeleted))
        {
            return DomainErrors.Roles.NotEligible(profile.Id);
        }

        // A grant to an admin or a revocation from a player changes nothing, and logs nothing.
        if ((role == AccountRole.Admin) != cmd.IsAdmin)
        {
            await accounts.SetAdminAsync(profile.Id, cmd.IsAdmin, ct);
            if (cmd.IsAdmin)
            {
                AccountLog.AdminRoleGranted(logger, profile.Id);
            }
            else
            {
                AccountLog.AdminRoleRevoked(logger, profile.Id);
            }
        }

        if (profile.SetAdmin(cmd.IsAdmin))
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
        }

        return Result.Success();
    }
}
