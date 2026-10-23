using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivateAccount;

public sealed class DeactivateAccountCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<DeactivateAccountCommand, Result>
{
    public async Task<Result> Handle(DeactivateAccountCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.UserId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFoundByUserId(cmd.UserId);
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
