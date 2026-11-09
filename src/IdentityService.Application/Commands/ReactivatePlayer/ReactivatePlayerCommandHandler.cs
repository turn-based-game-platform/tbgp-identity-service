using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ReactivatePlayer;

public sealed class ReactivatePlayerCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction,
    ILogger<ReactivatePlayerCommandHandler> logger)
    : IRequestHandler<ReactivatePlayerCommand, Result>
{
    public async Task<Result> Handle(ReactivatePlayerCommand cmd, CancellationToken ct)
    {
        // A deactivated profile is hidden by the global query filter, so load it ignoring the filter.
        var profile = await repository.GetByIdIncludingDeactivatedAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        var result = profile.Reactivate();
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
            AccountLog.PlayerReactivated(logger, profile.Id, profile.UserId);
        }

        return result;
    }
}
