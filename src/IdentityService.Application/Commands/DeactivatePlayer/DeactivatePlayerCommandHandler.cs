using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;

public sealed class DeactivatePlayerCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<DeactivatePlayerCommand, Result>
{
    public async Task<Result> Handle(DeactivatePlayerCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        var result = profile.Deactivate();
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
        }

        return result;
    }
}
