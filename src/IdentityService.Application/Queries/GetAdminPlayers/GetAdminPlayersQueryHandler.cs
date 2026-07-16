using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;

public sealed class GetAdminPlayersQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetAdminPlayersQuery, (List<PlayerProfileDto> Items, int TotalCount)>
{
    public async Task<(List<PlayerProfileDto> Items, int TotalCount)> Handle(GetAdminPlayersQuery query, CancellationToken ct)
    {
        var (items, totalCount) = await repository.GetPaginatedAsync(query.Page, query.PageSize, ct).ConfigureAwait(false);
        var dtos = items.Select(PlayerProfileDto.FromEntity).ToList();
        return (dtos, totalCount);
    }
}
