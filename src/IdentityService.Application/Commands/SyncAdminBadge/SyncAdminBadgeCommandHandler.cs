using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.SyncAdminBadge;

/// <summary>
/// Writes the badge — and evicts the cached profile — only when it changed, so an ordinary sign-in writes
/// nothing. An account without a profile has no badge to show.
/// </summary>
public sealed class SyncAdminBadgeCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<SyncAdminBadgeCommand, Result>
{
    public async Task<Result> Handle(SyncAdminBadgeCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.UserId, ct);
        if (profile is not null && profile.SetAdmin(cmd.IsAdmin))
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
        }

        return Result.Success();
    }
}
