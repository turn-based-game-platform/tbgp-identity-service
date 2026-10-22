using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.BanPlayer;

public sealed class BanPlayerCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<BanPlayerCommand, Result>
{
    public async Task<Result> Handle(BanPlayerCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        var result = profile.Ban(cmd.BannedByAdminId, cmd.Reason);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
        }

        return result;
    }
}
