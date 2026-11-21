using MediatR;
using Platform.Shared.Caching;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;

public sealed class GetPlayerByIdQueryHandler(
    IPlayerProfileRepository repository,
    IPlatformCache cache)
    : IRequestHandler<GetPlayerByIdQuery, PlayerProfileDto?>
{
    public async Task<PlayerProfileDto?> Handle(GetPlayerByIdQuery query, CancellationToken ct)
    {
        var key = PlayerCacheKeys.ById(query.PlayerId);

        var cached = await cache.GetAsync<PlayerProfileDto>(key, ct);
        if (cached is not null)
        {
            return cached;
        }

        var profile = await repository.GetPublicByIdAsync(query.PlayerId, ct);
        if (profile is null)
        {
            return null; // do not cache misses: an account confirming its e-mail is seen at once
        }

        var dto = PlayerProfileDto.FromEntity(profile);
        await cache.SetAsync(key, dto, PlayerCacheKeys.Ttl, ct);
        return dto;
    }
}
