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
    // Read through the cache; a profile the database does not have is not cached.
    public Task<PlayerProfileDto?> Handle(GetMyProfileQuery query, CancellationToken ct)
        => cache.GetOrSetAsync<PlayerProfileDto?>(
            PlayerCacheKeys.ByUser(query.UserId),
            async token => await repository.GetByUserIdAsync(query.UserId, token) is { } profile
                ? PlayerProfileDto.FromEntity(profile)
                : null,
            PlayerCacheKeys.Ttl,
            ct);
}
