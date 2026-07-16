using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetOnlinePlayers;

public sealed class GetOnlinePlayersQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetOnlinePlayersQuery, List<PlayerProfileDto>>
{
    public async Task<List<PlayerProfileDto>> Handle(GetOnlinePlayersQuery query, CancellationToken ct)
    {
        var profiles = await repository.GetOnlinePlayersAsync(ct).ConfigureAwait(false);
        return profiles.Select(PlayerProfileDto.FromEntity).ToList();
    }
}
