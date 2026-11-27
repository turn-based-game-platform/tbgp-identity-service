using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;

public sealed class UnbanPlayerCommandHandler(
    IPlayerProfileRepository repository,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<UnbanPlayerCommandHandler> logger)
    : IRequestHandler<UnbanPlayerCommand, Result>
{
    public async Task<Result> Handle(UnbanPlayerCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
        }

        var result = profile.Unban(clock.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
            AccountLog.PlayerUnbanned(logger, profile.Id, profile.UserId);
        }

        return result;
    }
}
