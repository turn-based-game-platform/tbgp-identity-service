using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UpdateNickname;

public sealed class UpdateNicknameCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<UpdateNicknameCommand, Result>
{
    public async Task<Result> Handle(UpdateNicknameCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        // Another player's nickname, whatever its case; the player's own in another case is theirs to take. Held first, as
        // a registration holds it, so a command racing for it waits and is told it is taken.
        await repository.HoldNicknameAsync(cmd.Nickname, ct);
        if (await repository.IsNicknameTakenAsync(cmd.Nickname, exceptId: profile.Id, ct))
        {
            return DomainErrors.PlayerProfile.NicknameTaken(cmd.Nickname);
        }

        var result = profile.SetNickname(cmd.Nickname);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
        }

        return result;
    }
}
