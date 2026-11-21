using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;

public sealed class UpdateDisplayNameCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<UpdateDisplayNameCommand, Result>
{
    public async Task<Result> Handle(UpdateDisplayNameCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFoundByUserId(cmd.PlayerId);
        }

        // Another player's name, whatever its case; the player's own in another case is theirs to take.
        if (await repository.IsDisplayNameTakenAsync(cmd.DisplayName, exceptProfileId: profile.Id, ct))
        {
            return DomainErrors.PlayerProfile.DisplayNameTaken(cmd.DisplayName);
        }

        var result = profile.SetDisplayName(cmd.DisplayName);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
        }

        return result;
    }
}
