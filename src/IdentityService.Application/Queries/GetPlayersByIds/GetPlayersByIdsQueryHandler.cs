using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;

public sealed class GetPlayersByIdsQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetPlayersByIdsQuery, List<PlayerProfileDto>>
{
    public async Task<List<PlayerProfileDto>> Handle(GetPlayersByIdsQuery query, CancellationToken ct)
    {
        if (query.Ids.Count == 0)
        {
            return [];
        }

        var profiles = await repository.GetPublicByIdsAsync(query.Ids, ct);
        return profiles.Select(PlayerProfileDto.FromEntity).ToList();
    }
}
