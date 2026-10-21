using MediatR;
using Platform.Shared.Caching;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;

public sealed class GetMyProfileQueryHandler(
    IPlayerProfileRepository repository,
    IPlatformCache cache)
    : IRequestHandler<GetMyProfileQuery, PlayerProfileDto?>
{
    public async Task<PlayerProfileDto?> Handle(GetMyProfileQuery query, CancellationToken ct)
    {
        var key = PlayerCacheKeys.ByUser(query.UserId);

        var cached = await cache.GetAsync<PlayerProfileDto>(key, ct);
        if (cached is not null)
        {
            return cached;
        }

        var profile = await repository.GetByUserIdAsync(query.UserId, ct);
        if (profile is null)
        {
            return null; // do not cache misses
        }

        var dto = PlayerProfileDto.FromEntity(profile);
        await cache.SetAsync(key, dto, PlayerCacheKeys.Ttl, ct);
        return dto;
    }
}
