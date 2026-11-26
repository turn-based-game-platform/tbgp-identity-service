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
    // Read through the cache; a profile players cannot see is not cached, so an account confirming its e-mail is seen
    // at once.
    public Task<PlayerProfileDto?> Handle(GetPlayerByIdQuery query, CancellationToken ct)
        => cache.GetOrSetAsync<PlayerProfileDto?>(
            PlayerCacheKeys.ById(query.PlayerId),
            async token => await repository.GetPublicByIdAsync(query.PlayerId, token) is { } profile
                ? PlayerProfileDto.FromEntity(profile)
                : null,
            PlayerCacheKeys.Ttl,
            ct);
}
