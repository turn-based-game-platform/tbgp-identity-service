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
        // A profile players cannot see answers as an unknown one.
        var profile = await PublicProfiles.ReadAsync(cache, repository, query.PlayerId, ct);
        return profile is null
            ? DomainErrors.PlayerProfile.NotFound(query.PlayerId)
            : Result<PlayerProfileDto>.Success(profile);
    }
}
