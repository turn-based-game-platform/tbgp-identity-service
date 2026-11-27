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

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivateAccount;

public sealed class DeactivateAccountCommandHandler(
    IPlayerProfileRepository repository,
    IAccountService accounts,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<DeactivateAccountCommandHandler> logger)
    : IRequestHandler<DeactivateAccountCommand, Result>
{
    public async Task<Result> Handle(DeactivateAccountCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.UserId, ct);
        if (profile is null)
        {
            return DomainErrors.PlayerProfile.NotFoundByUserId(cmd.UserId);
        }

        // The owner keeps their account: the seed makes an owner only while there is none, and a deactivated one still
        // holds the role, so the platform would be left without anyone to manage the admins.
        if (await accounts.GetRoleAsync(cmd.UserId, ct) == AccountRole.Owner)
        {
            return DomainErrors.Roles.OwnerCannotDeactivate();
        }

        var result = profile.Deactivate(clock.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
            cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));
            AccountLog.AccountDeactivated(logger, profile.Id, profile.UserId);
        }

        return result;
    }
}
