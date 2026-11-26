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

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;

public sealed class DeactivatePlayerCommandHandler(
    IPlayerProfileRepository repository,
    IAccountService accounts,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<DeactivatePlayerCommandHandler> logger)
    : IRequestHandler<DeactivatePlayerCommand, Result>
{
    public async Task<Result> Handle(DeactivatePlayerCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        // An admin never deactivates an admin or the owner; the owner takes the admin role away first.
        if ((await accounts.GetRoleAsync(profile.UserId, ct)).HoldsAdminRights())
        {
            return DomainErrors.Roles.Protected(profile.Id);
        }

        var result = profile.Deactivate(clock.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
            AccountLog.PlayerDeactivated(logger, profile.Id, profile.UserId);
        }

        return result;
    }
}
