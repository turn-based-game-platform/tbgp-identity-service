using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;

public sealed class GetMyProfileQueryHandler(
    IPlayerProfileRepository repository,
    IPlatformCache cache)
    : IRequestHandler<GetMyProfileQuery, Result<PlayerProfileDto>>
{
    public async Task<Result<PlayerProfileDto>> Handle(GetMyProfileQuery query, CancellationToken ct)
    {
        // Read through the cache; a profile the database does not have is not cached.
        var profile = await cache.GetOrSetAsync<PlayerProfileDto?>(
            PlayerCacheKeys.ByUser(query.UserId),
            async token => await repository.GetByUserIdAsync(query.UserId, token) is { } found
                ? PlayerProfileDto.FromEntity(found)
                : null,
            PlayerCacheKeys.Ttl,
            ct);

        return profile is null
            ? DomainErrors.PlayerProfile.NotFoundByUserId(query.UserId)
            : Result<PlayerProfileDto>.Success(profile);
    }
}
