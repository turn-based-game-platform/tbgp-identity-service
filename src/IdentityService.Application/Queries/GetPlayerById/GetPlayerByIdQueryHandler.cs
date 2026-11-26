using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;

public sealed class GetPlayerByIdQueryHandler(
    IPlayerProfileRepository repository,
    IPlatformCache cache)
    : IRequestHandler<GetPlayerByIdQuery, Result<PlayerProfileDto>>
{
    public async Task<Result<PlayerProfileDto>> Handle(GetPlayerByIdQuery query, CancellationToken ct)
    {
        // Read through the cache; a profile players cannot see is not cached, so an account confirming its e-mail is
        // seen at once — and it answers as an unknown one.
        var profile = await cache.GetOrSetAsync<PlayerProfileDto?>(
            PlayerCacheKeys.ById(query.PlayerId),
            async token => await repository.GetPublicByIdAsync(query.PlayerId, token) is { } found
                ? PlayerProfileDto.FromEntity(found)
                : null,
            PlayerCacheKeys.Ttl,
            ct);

        return profile is null
            ? DomainErrors.PlayerProfile.NotFound(query.PlayerId)
            : Result<PlayerProfileDto>.Success(profile);
    }
}
